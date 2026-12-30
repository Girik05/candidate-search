using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using CandidateSearch.Api.Domain;
using Xunit.Abstractions;

namespace CandidateSearch.Api.Tests;

/// <summary>
/// Imports into BOTH tenants at the same time, while both tenants search
/// continuously. Isolation is checked during the import (every row any
/// reader saw is later matched against its stored tenant, counts are
/// bounded, cross-tenant ids stay 404) and after it (exact counts and
/// exact id sets through the API).
///
/// "Import" runs through both ways rows enter the system:
///   - the API: concurrent POST /api/auth/register calls for both tenants,
///     interleaved, so many requests with different tenants are in flight
///     in the same process at once (a per-request tenant leak would show);
///   - a bulk job: batched EF inserts through tenant-scoped AppDbContexts,
///     one per tenant, running in parallel. Rows are added with TenantId
///     unset and stamped by SaveChanges from the context's tenant.
/// The same email addresses are imported into both tenants.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ConcurrentImportTests(TestHost host, ITestOutputHelper output)
{
    private const int Alpha = 1, Beta = 2;
    private const int ApiPerTenant = 40;            // BCrypt work factor 12 makes these the slow part
    private const int BulkAlpha = 2000, BulkBeta = 3000, BatchSize = 250;
    private const int ReadersPerTenant = 4;

    [Fact]
    public async Task Concurrent_imports_into_both_tenants_stay_isolated_during_and_after()
    {
        var tokens = new Dictionary<int, string>
        {
            [Alpha] = await host.LoginAsync("alpha", "user@example.com"),
            [Beta]  = await host.LoginAsync("beta", "user@example.com"),
        };
        var before = new Dictionary<int, long> { [Alpha] = await host.CountAsync(Alpha), [Beta] = await host.CountAsync(Beta) };
        var expectedAfter = new Dictionary<int, long>
        {
            [Alpha] = before[Alpha] + ApiPerTenant + BulkAlpha,
            [Beta]  = before[Beta] + ApiPerTenant + BulkBeta,
        };
        var otherIdsAtStart = new Dictionary<int, int[]>
        {
            [Alpha] = (await host.IdsAsync(Beta)).ToArray(),
            [Beta]  = (await host.IdsAsync(Alpha)).ToArray(),
        };
        var maxIdAtStart = await host.ScalarAsync<int>("SELECT max(id) FROM candidates");
        string Prefix(int t) => t == Alpha ? "A" : "B";

        // ---------- readers: search both tenants for as long as the import runs ----------
        var observed = new ConcurrentBag<(int ReaderTenant, int Id)>();
        var violations = new ConcurrentBag<string>();
        var totals = new ConcurrentDictionary<int, ConcurrentBag<int>>();
        totals[Alpha] = []; totals[Beta] = [];
        var readerRequests = 0;
        var importDone = new CancellationTokenSource();

        async Task Reader(int tenant, int seed)
        {
            var rnd = new Random(seed);
            var other = Prefix(tenant == Alpha ? Beta : Alpha);
            while (!importDone.IsCancellationRequested)
            {
                var page = rnd.Next(1, 4);   // newest first: page 1 shows rows as they are imported
                var res = await host.SearchAsync(tokens[tenant], $"?pageSize=100&page={page}");
                Interlocked.Increment(ref readerRequests);
                totals[tenant].Add(res.TotalCount);

                if (res.TotalCount < before[tenant] - 1 || res.TotalCount > expectedAfter[tenant] - 1)
                    violations.Add($"tenant {tenant} totalCount {res.TotalCount} outside [{before[tenant] - 1}, {expectedAfter[tenant] - 1}]");
                foreach (var item in res.Items)
                {
                    observed.Add((tenant, item.Id));
                    if (item.Name is { } n && (n.StartsWith($"Import{other}-") || n.StartsWith($"Bulk{other}-")))
                        violations.Add($"tenant {tenant} saw '{n}' (id {item.Id})");
                }

                if (rnd.Next(4) == 0)
                {
                    var foreignId = otherIdsAtStart[tenant][rnd.Next(otherIdsAtStart[tenant].Length)];
                    var byId = await host.GetAsync($"/api/candidates/{foreignId}", tokens[tenant]);
                    Interlocked.Increment(ref readerRequests);
                    if (byId.StatusCode != HttpStatusCode.NotFound)
                        violations.Add($"tenant {tenant} GET other tenant's id {foreignId}: {(int)byId.StatusCode}");
                }
            }
        }

        // ---------- writers ----------
        async Task ApiImport()
        {
            using var gate = new SemaphoreSlim(8);
            var jobs = Enumerable.Range(0, ApiPerTenant)
                .SelectMany(i => new[] { (Tenant: Alpha, Slug: "alpha", I: i), (Tenant: Beta, Slug: "beta", I: i) })
                .Select(async job =>
                {
                    await gate.WaitAsync();
                    try
                    {
                        var res = await host.Http.PostAsJsonAsync("/api/auth/register", new
                        {
                            tenant = job.Slug,
                            email = $"import-{job.I}@example.com",        // same address in both tenants
                            password = TestHost.Password,
                            name = $"Import{Prefix(job.Tenant)}-{job.I}",
                            location = "Kochi",
                            education = "B.Tech"
                        });
                        if (res.StatusCode != HttpStatusCode.Created)
                            violations.Add($"register {job.Slug} import-{job.I}: {(int)res.StatusCode}");
                    }
                    finally { gate.Release(); }
                });
            await Task.WhenAll(jobs);
        }

        async Task BulkImport(int tenant, int rows)
        {
            for (var start = 0; start < rows; start += BatchSize)
            {
                await using var ctx = host.NewContext(tenant);
                for (var i = start; i < Math.Min(start + BatchSize, rows); i++)
                    ctx.Candidates.Add(new Candidate
                    {
                        // TenantId deliberately not set: SaveChanges stamps the context's tenant.
                        Email = $"bulk-{i}@example.com",                    // same address in both tenants
                        PasswordHash = host.PasswordHash,
                        Name = $"Bulk{Prefix(tenant)}-{i}",
                        Location = i % 2 == 0 ? "Kochi" : "Pune",
                        Education = "MBA",
                        DateOfBirth = new DateOnly(1990, 1, 1).AddDays(i % 5000),
                        CreatedAt = DateTime.UtcNow
                    });
                await ctx.SaveChangesAsync();
            }
        }

        var clock = Stopwatch.StartNew();
        var readers = Enumerable.Range(0, ReadersPerTenant)
            .SelectMany(i => new[] { Reader(Alpha, 100 + i), Reader(Beta, 200 + i) })
            .ToArray();
        await Task.WhenAll(ApiImport(), BulkImport(Alpha, BulkAlpha), BulkImport(Beta, BulkBeta));
        var importSeconds = clock.Elapsed.TotalSeconds;
        var requestsDuringImport = Volatile.Read(ref readerRequests);
        importDone.Cancel();
        await Task.WhenAll(readers);

        // ---------- verify what the readers saw during the import ----------
        var distinctSeen = observed.Select(o => o.Id).Distinct().ToList();
        var storedTenant = await host.TenantsOfAsync(distinctSeen);
        var mismatches = observed.Where(o => storedTenant[o.Id] != o.ReaderTenant).ToList();
        var importedSeenDuring = new Dictionary<int, int>
        {
            [Alpha] = observed.Where(o => o.ReaderTenant == Alpha).Select(o => o.Id).Distinct().Count(id => id > maxIdAtStart),
            [Beta]  = observed.Where(o => o.ReaderTenant == Beta).Select(o => o.Id).Distinct().Count(id => id > maxIdAtStart),
        };

        Assert.Empty(violations);
        Assert.Empty(mismatches);
        Assert.True(requestsDuringImport >= 50, $"readers made only {requestsDuringImport} requests during the import");
        Assert.True(totals[Alpha].Min() < totals[Alpha].Max(), "alpha readers never saw the import in progress");
        Assert.True(totals[Beta].Min() < totals[Beta].Max(), "beta readers never saw the import in progress");

        // ---------- verify the end state ----------
        var after = new Dictionary<int, long> { [Alpha] = await host.CountAsync(Alpha), [Beta] = await host.CountAsync(Beta) };
        Assert.Equal(expectedAfter[Alpha], after[Alpha]);
        Assert.Equal(expectedAfter[Beta], after[Beta]);

        var apiAfter = new Dictionary<int, (int Total, int Ids)>();
        foreach (var t in new[] { Alpha, Beta })
        {
            var (total, ids) = await host.SearchAllAsync(tokens[t]);
            var own = await host.IdsAsync(t);
            own.Remove(await host.IdOfAsync(t, "user@example.com"));
            Assert.Equal(after[t] - 1, total);
            Assert.True(own.SetEquals(ids), $"tenant {t}: API ids differ from the stored ids");
            apiAfter[t] = (total, ids.Count);
        }

        var emailsInBoth = await host.ScalarAsync<long>("""
            SELECT count(*) FROM (
              SELECT email FROM candidates WHERE email LIKE 'import-%' OR email LIKE 'bulk-%'
              GROUP BY email HAVING count(*) = 2 AND count(DISTINCT tenant_id) = 2) s
            """);
        Assert.Equal(ApiPerTenant + Math.Min(BulkAlpha, BulkBeta), emailsInBoth);

        var wrongTenantRows = await host.ScalarAsync<long>("""
            SELECT count(*) FROM candidates
            WHERE ((name LIKE 'ImportA-%' OR name LIKE 'BulkA-%') AND tenant_id <> 1)
               OR ((name LIKE 'ImportB-%' OR name LIKE 'BulkB-%') AND tenant_id <> 2)
            """);
        Assert.Equal(0, wrongTenantRows);

        // ---------- evidence ----------
        output.WriteLine($"import, all concurrent: {ApiPerTenant} API registrations per tenant (interleaved, 8 in flight) + bulk EF import alpha {BulkAlpha} / beta {BulkBeta} rows in batches of {BatchSize}; took {importSeconds:F1} s");
        output.WriteLine($"readers: {ReadersPerTenant} per tenant searching continuously; {requestsDuringImport} requests during the import, {Volatile.Read(ref readerRequests)} in total");
        output.WriteLine($"before: alpha {before[Alpha]}, beta {before[Beta]} rows");
        output.WriteLine($"DURING: alpha totalCount seen {totals[Alpha].Min()} -> {totals[Alpha].Max()} (allowed {before[Alpha] - 1}..{expectedAfter[Alpha] - 1}); beta {totals[Beta].Min()} -> {totals[Beta].Max()} (allowed {before[Beta] - 1}..{expectedAfter[Beta] - 1})");
        output.WriteLine($"DURING: {observed.Count} result rows observed ({distinctSeen.Count} distinct ids, of which newly imported: alpha {importedSeenDuring[Alpha]}, beta {importedSeenDuring[Beta]}); checked against stored tenant_id: {mismatches.Count} from the wrong tenant");
        output.WriteLine($"DURING: name-prefix leaks {violations.Count(v => v.Contains("saw"))}, cross-tenant GET-by-id not 404: {violations.Count(v => v.Contains("GET"))}, out-of-range counts {violations.Count(v => v.Contains("outside"))}");
        output.WriteLine($"AFTER: stored alpha {after[Alpha]} (expected {expectedAfter[Alpha]}), beta {after[Beta]} (expected {expectedAfter[Beta]})");
        output.WriteLine($"AFTER: API alpha totalCount {apiAfter[Alpha].Total}, {apiAfter[Alpha].Ids} ids = stored alpha ids minus caller; beta totalCount {apiAfter[Beta].Total}, {apiAfter[Beta].Ids} ids = stored beta ids minus caller");
        output.WriteLine($"AFTER: emails present once in EACH tenant: {emailsInBoth} (= {ApiPerTenant} import-N + {Math.Min(BulkAlpha, BulkBeta)} bulk-N); rows whose name says one tenant but stored in the other: {wrongTenantRows}");
    }
}
