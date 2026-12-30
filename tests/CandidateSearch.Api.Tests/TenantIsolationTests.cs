using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CandidateSearch.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Xunit.Abstractions;

namespace CandidateSearch.Api.Tests;

/// <summary>
/// Task 14 evidence. Every expected value is computed from the database
/// itself (admin connection, no query filter), never hardcoded, so the
/// assertions are "the API agrees with what is stored for this tenant".
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class TenantIsolationTests(TestHost host, ITestOutputHelper output)
{
    private const int Alpha = 1, Beta = 2;

    [Fact]
    public async Task Same_email_registers_in_both_tenants_and_conflicts_within_one()
    {
        var email = $"same.{Guid.NewGuid():N}@example.com";
        object Body(string tenant) => new { tenant, email, password = TestHost.Password, name = "Same Person" };

        var a = await host.Http.PostAsJsonAsync("/api/auth/register", Body("alpha"));
        var b = await host.Http.PostAsJsonAsync("/api/auth/register", Body("beta"));
        var again = await host.Http.PostAsJsonAsync("/api/auth/register", Body("alpha"));

        Assert.Equal(HttpStatusCode.Created, a.StatusCode);
        Assert.Equal(HttpStatusCode.Created, b.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var rows = await host.ScalarAsync<long>($"SELECT count(DISTINCT tenant_id) FROM candidates WHERE email = '{email}'");
        Assert.Equal(2, rows);

        // Logging in picks the account by tenant: two different identities.
        var tokenA = await host.LoginAsync("alpha", email);
        var tokenB = await host.LoginAsync("beta", email);
        Assert.Equal("1", TestHost.TenantClaim(tokenA));
        Assert.Equal("2", TestHost.TenantClaim(tokenB));
        var meA = await (await host.GetAsync("/api/candidates/me", tokenA)).Content.ReadFromJsonAsync<JsonElement>();
        var meB = await (await host.GetAsync("/api/candidates/me", tokenB)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEqual(meA.GetProperty("id").GetInt32(), meB.GetProperty("id").GetInt32());

        // The seed's own caller, user@example.com, is likewise one account per tenant.
        var seededA = await host.IdOfAsync(Alpha, "user@example.com");
        var seededB = await host.IdOfAsync(Beta, "user@example.com");

        output.WriteLine($"register {email}: alpha {(int)a.StatusCode}, beta {(int)b.StatusCode}, alpha again {(int)again.StatusCode}");
        output.WriteLine($"rows with that email: {rows} tenants; login alpha -> tenant_id {TestHost.TenantClaim(tokenA)}, /me id {meA.GetProperty("id")}; login beta -> tenant_id {TestHost.TenantClaim(tokenB)}, /me id {meB.GetProperty("id")}");
        output.WriteLine($"seeded user@example.com: alpha id {seededA}, beta id {seededB}");
    }

    [Theory]
    [InlineData("")]
    [InlineData("&location=Kochi")]
    [InlineData("&education=B.Tech,MBA,M.Tech")]
    [InlineData("&minAge=20&maxAge=60&sortBy=age&sortOrder=asc")]
    public async Task Search_returns_only_the_callers_tenant_with_exact_counts(string filter)
    {
        foreach (var (tenantId, slug, other) in new[] { (Alpha, "alpha", Beta), (Beta, "beta", Alpha) })
        {
            var token = await host.LoginAsync(slug, "user@example.com");
            var caller = await host.IdOfAsync(tenantId, "user@example.com");

            var (total, ids) = await host.SearchAllAsync(token, filter);
            var stored = await host.TenantsOfAsync(ids);

            Assert.All(ids, id => Assert.Equal(tenantId, stored[id]));
            Assert.Equal(ids.Count, ids.Distinct().Count());
            Assert.Equal(total, ids.Count);
            Assert.DoesNotContain(caller, ids);

            if (filter == "")
            {
                // Unfiltered: exactly every row of this tenant except the caller.
                var own = await host.IdsAsync(tenantId);
                own.Remove(caller);
                Assert.True(own.SetEquals(ids));
            }

            var otherCount = await host.CountAsync(other);
            output.WriteLine($"search{(filter == "" ? " (no filter)" : " " + filter)} as {slug}: totalCount {total}, ids returned {ids.Count}, " +
                             $"ids stored in {slug} {ids.Count(id => stored[id] == tenantId)}, ids from the other tenant 0 " +
                             $"(other tenant holds {otherCount} rows)");
        }
    }

    [Fact]
    public async Task Another_tenants_id_is_404_identical_to_a_missing_id()
    {
        var tokenA = await host.LoginAsync("alpha", "user@example.com");
        var tokenB = await host.LoginAsync("beta", "user@example.com");
        var betaIds = await host.IdsAsync(Beta);
        var missing = await host.ScalarAsync<int>("SELECT max(id) + 1000 FROM candidates");

        var missingRes = await host.GetAsync($"/api/candidates/{missing}", tokenA);
        var missingBody = WithoutTraceId(await missingRes.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, missingRes.StatusCode);

        foreach (var id in betaIds)
        {
            var res = await host.GetAsync($"/api/candidates/{id}", tokenA);
            Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
            Assert.Equal(missingRes.Content.Headers.ContentType?.MediaType, res.Content.Headers.ContentType?.MediaType);
            Assert.Equal(missingBody, WithoutTraceId(await res.Content.ReadAsStringAsync()));

            Assert.Equal(HttpStatusCode.OK, (await host.GetAsync($"/api/candidates/{id}", tokenB)).StatusCode);
        }

        output.WriteLine($"alpha token, GET every beta id ({betaIds.Count} ids): all 404, body identical to missing id {missing} (traceId aside): {missingBody}");
        output.WriteLine($"beta token, same {betaIds.Count} ids: all 200");
        output.WriteLine($"never 403: a 403 would confirm the id exists in another tenant");
    }

    [Fact]
    public async Task Tampering_with_request_parameters_changes_nothing()
    {
        var token = await host.LoginAsync("alpha", "user@example.com");
        var betaId = (await host.IdsAsync(Beta)).Min();
        var baseline = await host.SearchAllAsync(token);

        // Query string and headers that name the other tenant.
        var viaQuery = await host.SearchAllAsync(token, "&tenantId=2&tenant_id=2&tenant=beta&TenantId=2");
        var viaHeaders = await host.SearchAsync(token, "?pageSize=100",
            ("X-Tenant-Id", "2"), ("X-Tenant", "beta"), ("tenant_id", "2"));
        Assert.Equal(baseline.TotalCount, viaQuery.TotalCount);
        Assert.Equal(baseline.Ids, viaQuery.Ids);
        Assert.Equal(baseline.TotalCount, viaHeaders.TotalCount);

        var byId = await host.GetAsync($"/api/candidates/{betaId}?tenantId=2&tenant=beta", token, ("X-Tenant-Id", "2"));
        Assert.Equal(HttpStatusCode.NotFound, byId.StatusCode);

        // Extra tenant fields in a login / register body are ignored: the slug decides.
        var login = await host.Http.PostAsJsonAsync("/api/auth/login",
            new { tenant = "alpha", tenantId = 2, tenant_id = 2, email = "user@example.com", password = TestHost.Password });
        var loginToken = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        Assert.Equal("1", TestHost.TenantClaim(loginToken));

        var regEmail = $"tamper.{Guid.NewGuid():N}@example.com";
        var reg = await host.Http.PostAsJsonAsync("/api/auth/register",
            new { tenant = "alpha", tenantId = 2, tenant_id = 2, email = regEmail, password = TestHost.Password });
        Assert.Equal(HttpStatusCode.Created, reg.StatusCode);
        var regTenant = await host.ScalarAsync<int>($"SELECT tenant_id FROM candidates WHERE email = '{regEmail}'");
        Assert.Equal(Alpha, regTenant);

        // The claim itself: edited payload with the original signature -> 401.
        var parts = token.Split('.');
        var payload = JsonNode.Parse(Base64UrlDecode(parts[1]))!.AsObject();
        payload["tenant_id"] = "2";
        var forged = $"{parts[0]}.{Base64UrlEncode(Encoding.UTF8.GetBytes(payload.ToJsonString()))}.{parts[2]}";
        var forgedRes = await host.GetAsync("/api/candidates/search", forged);
        Assert.Equal(HttpStatusCode.Unauthorized, forgedRes.StatusCode);

        // Correctly signed, but no usable tenant_id -> 401 (OnTokenValidated).
        var caller = await host.IdOfAsync(Alpha, "user@example.com");
        var noTenant = await host.GetAsync("/api/candidates/search", Sign(caller, tenantClaim: null));
        var badTenant = await host.GetAsync("/api/candidates/search", Sign(caller, tenantClaim: "beta"));
        var zeroTenant = await host.GetAsync("/api/candidates/search", Sign(caller, tenantClaim: "0"));
        Assert.Equal(HttpStatusCode.Unauthorized, noTenant.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, badTenant.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, zeroTenant.StatusCode);

        output.WriteLine($"alpha search baseline: totalCount {baseline.TotalCount}");
        output.WriteLine($"  + ?tenantId=2&tenant_id=2&tenant=beta&TenantId=2: totalCount {viaQuery.TotalCount}, same ids in same order: {baseline.Ids.SequenceEqual(viaQuery.Ids)}");
        output.WriteLine($"  + headers X-Tenant-Id: 2, X-Tenant: beta, tenant_id: 2: totalCount {viaHeaders.TotalCount}");
        output.WriteLine($"GET beta id {betaId} with ?tenantId=2&tenant=beta and X-Tenant-Id: 2: {(int)byId.StatusCode}");
        output.WriteLine($"login body {{tenant:alpha, tenantId:2, tenant_id:2}}: token tenant_id = {TestHost.TenantClaim(loginToken)}");
        output.WriteLine($"register body {{tenant:alpha, tenantId:2, tenant_id:2}}: {(int)reg.StatusCode}, stored tenant_id = {regTenant}");
        output.WriteLine($"token with payload edited to tenant_id 2, original signature: {(int)forgedRes.StatusCode}");
        output.WriteLine($"validly signed token, no tenant_id: {(int)noTenant.StatusCode}; tenant_id \"beta\": {(int)badTenant.StatusCode}; tenant_id \"0\": {(int)zeroTenant.StatusCode}");
    }

    [Fact]
    public async Task Global_filter_adds_the_tenant_predicate_to_queries_that_never_mention_it()
    {
        // 1. The SQL the running API sent for GET /api/candidates/{id}, whose
        //    LINQ is just .Where(c => c.Id == id).
        var token = await host.LoginAsync("alpha", "user@example.com");
        var anyId = (await host.IdsAsync(Alpha)).Min();
        host.Sql.Clear();
        Assert.Equal(HttpStatusCode.OK, (await host.GetAsync($"/api/candidates/{anyId}", token)).StatusCode);
        var byIdSql = host.Sql.Commands.Single(c => c.Contains("c.id = @id"));
        Assert.Contains("WHERE c.tenant_id = @ef_filter__CurrentTenantId AND c.id = @id", byIdSql);

        host.Sql.Clear();
        await host.SearchAsync(token, "?location=Pune");
        var searchSql = host.Sql.Commands.Where(c => c.Contains("FROM candidates")).ToList();
        Assert.NotEmpty(searchSql);
        Assert.All(searchSql, s => Assert.Contains("c.tenant_id = @ef_filter__CurrentTenantId", s));

        // 2. The same, from a bare context, as any future code would write it.
        await using var ctx = host.NewContext(Alpha);
        var linq = ctx.Candidates.Where(c => c.Email == "user@example.com");
        var queryString = linq.ToQueryString();
        Assert.Contains("c.tenant_id = @ef_filter__CurrentTenantId", queryString);

        // 3. Fails closed: no tenant in context -> no rows, although rows exist.
        await using var none = host.NewContext(tenantId: null);
        var visibleWithoutTenant = await none.Candidates.CountAsync();
        var stored = await host.ScalarAsync<long>("SELECT count(*) FROM candidates");
        Assert.Equal(0, visibleWithoutTenant);

        output.WriteLine("GET /api/candidates/{id} — LINQ: _db.Candidates.Where(c => c.Id == id) — SQL sent:");
        output.WriteLine(Indent(SqlOnly(byIdSql)));
        output.WriteLine($"GET /api/candidates/search?location=Pune — {searchSql.Count} statements, every one with the tenant predicate:");
        foreach (var s in searchSql) output.WriteLine(Indent(SqlOnly(s)));
        output.WriteLine("ctx.Candidates.Where(c => c.Email == \"user@example.com\").ToQueryString():");
        output.WriteLine(Indent(queryString));
        output.WriteLine($"context with no tenant: CountAsync() = {visibleWithoutTenant}, rows actually stored = {stored}");
    }

    [Fact]
    public async Task Writes_cannot_cross_tenants()
    {
        var betaRow = await host.IdOfAsync(Beta, "beta-1@example.com");
        var nameBefore = await host.ScalarAsync<string>($"SELECT name FROM candidates WHERE id = {betaRow}");

        // Insert into another tenant.
        await using (var ctx = host.NewContext(Alpha))
        {
            ctx.Candidates.Add(NewCandidate(tenantId: Beta, "cross.insert@example.com"));
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ctx.SaveChangesAsync());
            output.WriteLine($"alpha context, insert with TenantId = 2: {ex.Message}");
        }

        // Update / delete another tenant's row, attached by id (the filter stops it being loaded at all).
        await using (var ctx = host.NewContext(Alpha))
        {
            Assert.Null(await ctx.Candidates.FirstOrDefaultAsync(c => c.Id == betaRow));
            var stub = NewCandidate(Beta, "beta-1@example.com");
            stub.Id = betaRow;
            ctx.Attach(stub);
            stub.Name = "overwritten";
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ctx.SaveChangesAsync());
            output.WriteLine($"alpha context, beta row {betaRow}: load -> null; attach + update -> {ex.Message}");
        }
        await using (var ctx = host.NewContext(Alpha))
        {
            var stub = NewCandidate(Beta, "beta-1@example.com");
            stub.Id = betaRow;
            ctx.Remove(stub);
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ctx.SaveChangesAsync());
            output.WriteLine($"alpha context, attach + delete beta row {betaRow}: {ex.Message}");
        }
        Assert.Equal(nameBefore, await host.ScalarAsync<string>($"SELECT name FROM candidates WHERE id = {betaRow}"));

        // Moving an own row to another tenant.
        var alphaRow = await host.IdOfAsync(Alpha, "alpha-1@example.com");
        await using (var ctx = host.NewContext(Alpha))
        {
            var row = await ctx.Candidates.SingleAsync(c => c.Id == alphaRow);
            row.TenantId = Beta;
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ctx.SaveChangesAsync());
            output.WriteLine($"alpha context, own row {alphaRow} with TenantId changed to 2: {ex.Message}");
        }

        // No tenant at all.
        await using (var ctx = host.NewContext(tenantId: null))
        {
            ctx.Candidates.Add(NewCandidate(tenantId: 0, "no.tenant@example.com"));
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ctx.SaveChangesAsync());
            output.WriteLine($"context with no tenant, insert: {ex.Message}");
        }

        output.WriteLine($"beta row {betaRow} name afterwards: \"{nameBefore}\" (unchanged); stray inserts: " +
                         await host.ScalarAsync<long>("SELECT count(*) FROM candidates WHERE email IN ('cross.insert@example.com','no.tenant@example.com')"));
    }

    // ---------- helpers ----------

    private Candidate NewCandidate(int tenantId, string email) => new()
    {
        TenantId = tenantId,
        Email = email,
        PasswordHash = host.PasswordHash,
        Name = "Test",
        CreatedAt = DateTime.UtcNow
    };

    private static string Sign(int candidateId, string? tenantClaim)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, candidateId.ToString()),
            new(ClaimTypes.NameIdentifier, candidateId.ToString()),
            new(JwtRegisteredClaimNames.Email, "user@example.com"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        if (tenantClaim is not null) claims.Add(new Claim("tenant_id", tenantClaim));
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestHost.SigningKey));
        var now = DateTime.UtcNow;
        var jwt = new JwtSecurityToken(TestHost.Issuer, TestHost.Audience, claims, now, now.AddMinutes(5),
            new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }

    private static string WithoutTraceId(string json)
    {
        var node = JsonNode.Parse(json)!.AsObject();
        node.Remove("traceId");
        return node.ToJsonString();
    }

    private static string SqlOnly(string logMessage) =>
        string.Join('\n', logMessage.Split('\n').Skip(1).Select(l => l.Trim()));

    private static string Indent(string text) =>
        string.Join('\n', text.Split('\n').Select(l => "    " + l.TrimEnd()));

    private static byte[] Base64UrlDecode(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
