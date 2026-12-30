using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using CandidateSearch.Api.Data;
using CandidateSearch.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CandidateSearch.Api.Tests;

/// <summary>
/// One real PostgreSQL database (candidate_search_test, recreated per run)
/// and one in-process API over it, shared by every test in the collection.
///
/// The database is reached directly as the owner role for setup and for
/// ground truth ("which tenant does row X really belong to"). That admin
/// path is deliberately NOT subject to the EF query filter: it is how the
/// tests check the API's answers against what is actually stored.
/// </summary>
public sealed class TestHost : IAsyncLifetime
{
    public const string Password = "Password@123";

    // No connection string or key is hardcoded: the server comes from
    // TEST_PG_CONNECTION, else from the API's appsettings.Development.json
    // (with Database replaced); the signing key is random per test run.
    public const string DatabaseName = "candidate_search_test";
    public static readonly string SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
    public const string Issuer = "candidate-search-api";
    public const string Audience = "candidate-search-client";

    public string ConnectionString { get; }
    private readonly string _serverConnectionString;

    public NpgsqlDataSource Db { get; private set; } = null!;
    public ApiFactory Factory { get; private set; } = null!;
    public HttpClient Http { get; private set; } = null!;
    public SqlCapture Sql { get; } = new();
    public string PasswordHash { get; private set; } = null!;

    public TestHost()
    {
        _serverConnectionString = ServerConnectionString();
        ConnectionString = new NpgsqlConnectionStringBuilder(_serverConnectionString) { Database = DatabaseName }.ConnectionString;
    }

    private static string ServerConnectionString()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable("TEST_PG_CONNECTION");
        if (!string.IsNullOrWhiteSpace(fromEnvironment)) return fromEnvironment;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string Settings(DirectoryInfo d) => Path.Combine(d.FullName, "src", "CandidateSearch.Api", "appsettings.Development.json");
        while (dir is not null && !File.Exists(Settings(dir))) dir = dir.Parent;
        if (dir is null)
            throw new InvalidOperationException("Set TEST_PG_CONNECTION (an Npgsql connection string to a PostgreSQL server).");

        return new ConfigurationBuilder().AddJsonFile(Settings(dir)).Build().GetConnectionString("Postgres")
               ?? throw new InvalidOperationException("No ConnectionStrings:Postgres in appsettings.Development.json; set TEST_PG_CONNECTION.");
    }

    public async Task InitializeAsync()
    {
        // 1. A fresh database, migrated by the real migrations.
        await using (var server = NpgsqlDataSource.Create(_serverConnectionString))
        {
            await using var drop = server.CreateCommand($"DROP DATABASE IF EXISTS {DatabaseName} WITH (FORCE)");
            await drop.ExecuteNonQueryAsync();
            await using var create = server.CreateCommand($"CREATE DATABASE {DatabaseName}");
            await create.ExecuteNonQueryAsync();
        }
        await using (var ctx = NewContext(tenantId: null))
            await ctx.Database.MigrateAsync();

        Db = NpgsqlDataSource.Create(ConnectionString);

        // 2. Two tenants with overlapping data (one hash for every row, as seed.sql does).
        PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password, 12);
        await SeedAsync();

        // 3. The API, configured through environment variables so the values
        //    are visible to Program.cs's eager configuration reads.
        Environment.SetEnvironmentVariable("ConnectionStrings__Postgres", ConnectionString);
        Environment.SetEnvironmentVariable("Jwt__SigningKey", SigningKey);
        Factory = new ApiFactory(Sql);
        Http = Factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        Http?.Dispose();
        if (Factory is not null) await Factory.DisposeAsync();
        if (Db is not null) await Db.DisposeAsync();
    }

    /// <summary>
    /// alpha (1) and beta (2) each have:
    ///   - user@example.com, the caller (the SAME email in both tenants);
    ///   - 20 shared-N@example.com rows identical in both tenants (email,
    ///     name, every attribute), the overlap that would expose a leak;
    ///   - tenant-only rows: 20 in alpha, 5 in beta.
    /// </summary>
    private async Task SeedAsync()
    {
        const string sql = """
            INSERT INTO candidates (tenant_id, email, password_hash, name, date_of_birth, gender, location, education, created_at, last_login_at)
            SELECT t, 'user@example.com', @hash, 'Caller ' || t, date '1996-01-01', 'Male', 'Kochi', 'B.Tech', now() - interval '400 days', NULL
            FROM (VALUES (1), (2)) v(t);

            INSERT INTO candidates (tenant_id, email, password_hash, name, date_of_birth, gender, location, education, created_at, last_login_at)
            SELECT t, 'shared-' || i || '@example.com', @hash, 'Shared ' || i, date '1980-01-01' + i * 300,
                   CASE WHEN i % 2 = 0 THEN 'Male' ELSE 'Female' END,
                   (ARRAY['Kochi','Pune','Delhi'])[1 + i % 3], (ARRAY['B.Tech','MBA','M.Tech'])[1 + i % 3],
                   now() - i * interval '1 day', now() - i * interval '1 hour'
            FROM generate_series(1, 20) i, (VALUES (1), (2)) v(t);

            INSERT INTO candidates (tenant_id, email, password_hash, name, date_of_birth, gender, location, education, created_at, last_login_at)
            SELECT 1, 'alpha-' || i || '@example.com', @hash, 'AlphaOnly ' || i, date '1985-01-01' + i * 200, 'Female', 'Kochi', 'MBA',
                   now() - i * interval '2 days', NULL
            FROM generate_series(1, 20) i;

            INSERT INTO candidates (tenant_id, email, password_hash, name, date_of_birth, gender, location, education, created_at, last_login_at)
            SELECT 2, 'beta-' || i || '@example.com', @hash, 'BetaOnly ' || i, date '1985-01-01' + i * 200, 'Male', 'Kochi', 'MBA',
                   now() - i * interval '2 days', NULL
            FROM generate_series(1, 5) i;
            """;
        await using var cmd = Db.CreateCommand(sql);
        cmd.Parameters.AddWithValue("hash", PasswordHash);
        await cmd.ExecuteNonQueryAsync();
    }

    // ---------- direct EF access, as a background job would use it ----------

    public AppDbContext NewContext(int? tenantId) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).Options, new FixedTenant(tenantId));

    private sealed class FixedTenant(int? id) : ITenantContext
    {
        public int? TenantId => id;
        public void Use(int tenantId) => throw new NotSupportedException();
    }

    // ---------- ground truth (admin connection, no query filter) ----------

    public async Task<long> CountAsync(int tenantId)
    {
        await using var cmd = Db.CreateCommand("SELECT count(*) FROM candidates WHERE tenant_id = @t");
        cmd.Parameters.AddWithValue("t", tenantId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    public async Task<HashSet<int>> IdsAsync(int tenantId)
    {
        var ids = new HashSet<int>();
        await using var cmd = Db.CreateCommand("SELECT id FROM candidates WHERE tenant_id = @t");
        cmd.Parameters.AddWithValue("t", tenantId);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) ids.Add(r.GetInt32(0));
        return ids;
    }

    public async Task<int> IdOfAsync(int tenantId, string email)
    {
        await using var cmd = Db.CreateCommand("SELECT id FROM candidates WHERE tenant_id = @t AND email = @e");
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("e", email);
        return (int)(await cmd.ExecuteScalarAsync())!;
    }

    /// <summary>The stored tenant of each id.</summary>
    public async Task<Dictionary<int, int>> TenantsOfAsync(IEnumerable<int> ids)
    {
        var map = new Dictionary<int, int>();
        await using var cmd = Db.CreateCommand("SELECT id, tenant_id FROM candidates WHERE id = ANY(@ids)");
        cmd.Parameters.AddWithValue("ids", ids.Distinct().ToArray());
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) map[r.GetInt32(0)] = r.GetInt32(1);
        return map;
    }

    public async Task<T> ScalarAsync<T>(string sql)
    {
        await using var cmd = Db.CreateCommand(sql);
        return (T)(await cmd.ExecuteScalarAsync())!;
    }

    // ---------- API helpers ----------

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<string> LoginAsync(string tenant, string email, string password = Password)
    {
        var res = await Http.PostAsJsonAsync("/api/auth/login", new { tenant, email, password });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("token").GetString()!;
    }

    public async Task<HttpResponseMessage> GetAsync(string url, string token, params (string Name, string Value)[] headers)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        foreach (var (name, value) in headers) req.Headers.TryAddWithoutValidation(name, value);
        return await Http.SendAsync(req);
    }

    public async Task<SearchPage> SearchAsync(string token, string query = "", params (string Name, string Value)[] headers)
    {
        var res = await GetAsync($"/api/candidates/search{query}", token, headers);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<SearchPage>(Json))!;
    }

    /// <summary>Every id search returns for this caller, walking all pages.</summary>
    public async Task<(int TotalCount, List<int> Ids)> SearchAllAsync(string token, string filter = "")
    {
        var ids = new List<int>();
        var first = await SearchAsync(token, $"?pageSize=100&page=1{filter}");
        ids.AddRange(first.Items.Select(i => i.Id));
        var pages = (first.TotalCount + 99) / 100;
        for (var p = 2; p <= pages; p++)
            ids.AddRange((await SearchAsync(token, $"?pageSize=100&page={p}{filter}")).Items.Select(i => i.Id));
        return (first.TotalCount, ids);
    }

    /// <summary>The tenant_id claim of a token, read without validation (evidence only).</summary>
    public static string TenantClaim(string token)
    {
        var payload = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        using var doc = JsonDocument.Parse(Convert.FromBase64String(payload));
        return doc.RootElement.GetProperty("tenant_id").GetString()!;
    }
}

public sealed record SearchPage(int Page, int PageSize, int TotalCount, List<SearchItem> Items);
public sealed record SearchItem(int Id, string? Name);

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<TestHost>
{
    public const string Name = "api";
}

/// <summary>The real Program, on TestServer, in a "Testing" environment (no user-secrets).</summary>
public sealed class ApiFactory(SqlCapture sql) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureLogging(logging =>
        {
            logging.ClearProviders();
            logging.SetMinimumLevel(LogLevel.Warning);
            logging.AddFilter(SqlCapture.Category, LogLevel.Information);
            logging.AddProvider(sql);
        });
    }
}

/// <summary>Records the SQL text EF Core sends, from its own command log.</summary>
public sealed class SqlCapture : ILoggerProvider
{
    public const string Category = "Microsoft.EntityFrameworkCore.Database.Command";
    private readonly ConcurrentQueue<string> _commands = new();

    public IReadOnlyList<string> Commands => _commands.ToArray();
    public void Clear() => _commands.Clear();

    public ILogger CreateLogger(string categoryName) => new Logger(categoryName == Category ? _commands : null);
    public void Dispose() { }

    private sealed class Logger(ConcurrentQueue<string>? sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => sink is not null;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (sink is not null) sink.Enqueue(formatter(state, exception));
        }
    }
}
