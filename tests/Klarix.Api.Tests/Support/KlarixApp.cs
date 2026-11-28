using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Klarix.Api.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Klarix.Api.Tests.Support;

// Where the full-app tests find PostgreSQL. Locally: a throwaway container, e.g.
//   docker run -d --rm --name klarix-tests-pg -e POSTGRES_PASSWORD="$PGPW" -p 127.0.0.1:55433:5432 postgres:19   (18 is supported too)
//   KLARIX_TEST_PG="Host=127.0.0.1;Port=55433;Username=postgres;Password=$PGPW"
// where $PGPW is a throwaway value generated for that container (for example: PGPW=$(openssl rand -hex 24)).
// Every test app gets its own database (created by the app's migrations, dropped afterwards).
// Without KLARIX_TEST_PG the full-app tests are skipped; with KLARIX_REQUIRE_DB_TESTS=1 (CI) a missing
// database is a failure, never a silent skip.
public static class PgTest
{
    public static string? ConnectionString { get; } = Environment.GetEnvironmentVariable("KLARIX_TEST_PG");

    private static bool Required => Environment.GetEnvironmentVariable("KLARIX_REQUIRE_DB_TESTS") == "1";

    public static void Require()
    {
        if (!string.IsNullOrWhiteSpace(ConnectionString)) return;
        if (Required) Assert.Fail("KLARIX_TEST_PG is not set but KLARIX_REQUIRE_DB_TESTS=1: the full-app tests need a PostgreSQL server.");
        Assert.Skip("KLARIX_TEST_PG is not set: the full-app tests need a throwaway PostgreSQL server (see Support/KlarixApp.cs).");
    }
}

// The real Klarix.Api (Program.cs, real middleware order, real controllers) in an in-memory test server,
// backed by a throwaway PostgreSQL database and a throwaway data folder. Nothing of the developer's data is touched.
public abstract class KlarixApp : IAsyncLifetime
{
    public const string AdminUser = "root";
    public static readonly string AdminPassword = TestSecrets.Password();   // generated per test run, never written down
    public const string RemoteIpHeader = "X-Test-Remote-Ip";

    private static readonly SemaphoreSlim EnvLock = new(1, 1);

    private readonly Dictionary<string, string> _settings;
    private readonly TempDir _data = new();
    private string? _database;
    private Factory? _factory;
    private string? _adminToken;
    private readonly SemaphoreSlim _adminLock = new(1, 1);

    // settings use configuration keys as the app reads them ("ALLOWED_HOSTS", "TRUSTED_PROXIES", ...).


    protected KlarixApp(Dictionary<string, string> settings) => _settings = settings;

    public string DataPath => _data.Path;

    // The running app's service provider (for tests that check how the app was configured).
    public IServiceProvider Services => _factory!.Services;

    // Runs before the app starts, with the name of this app's (still missing) database: a subclass can create it and
    // fill it with the state of an older version, so the app's start has to upgrade it.
    protected virtual Task BeforeStartAsync(NpgsqlConnectionStringBuilder server, string database) => Task.CompletedTask;

    public async ValueTask InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(PgTest.ConnectionString)) return;   // tests report skip/fail themselves via PgTest.Require()

        var pg = new NpgsqlConnectionStringBuilder(PgTest.ConnectionString);
        _database = "klarix_test_" + Guid.NewGuid().ToString("N")[..12];
        await BeforeStartAsync(pg, _database);

        var env = new Dictionary<string, string>
        {
            ["Jwt__Secret"] = TestConfig.RandomSecret(),
            ["Encryption__Key"] = TestConfig.RandomSecret(),
            ["DATA_PATH"] = _data.Path,
            ["DB_HOST"] = pg.Host ?? "127.0.0.1",
            ["DB_PORT"] = pg.Port.ToString(),
            ["DB_NAME"] = _database,
            ["DB_USER"] = pg.Username ?? "postgres",
            ["DB_PASSWORD"] = pg.Password ?? "",
            ["ASPNETCORE_ENVIRONMENT"] = "Production",
        };
        foreach (var (k, v) in _settings) env[k.Replace(":", "__")] = v;

        // Program.cs reads secrets and the database settings straight from the environment while it starts,
        // so the variables are set for exactly that moment, one app at a time, and restored afterwards.
        await EnvLock.WaitAsync();
        var previous = env.Keys.ToDictionary(k => k, Environment.GetEnvironmentVariable);
        try
        {
            foreach (var (k, v) in env) Environment.SetEnvironmentVariable(k, v);
            _factory = new Factory();
            _ = _factory.Server;   // starts the host: runs the migrations and the first-run setup code
        }
        finally
        {
            foreach (var (k, v) in previous) Environment.SetEnvironmentVariable(k, v);
            EnvLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null) await _factory.DisposeAsync();
        if (_database is not null && PgTest.ConnectionString is { } admin)
        {
            var builder = new NpgsqlConnectionStringBuilder(admin) { Database = "postgres", Pooling = false };
            await using var conn = new NpgsqlConnection(builder.ConnectionString);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)", conn);
            await cmd.ExecuteNonQueryAsync();
        }
        _data.Dispose();
    }

    // Runs SQL directly against this app's database (to set up states the API cannot create, e.g. a stored
    // passkey or an old refresh token). Returns the number of affected rows.
    public async Task<int> ExecuteSqlAsync(string sql)
    {
        var builder = new NpgsqlConnectionStringBuilder(PgTest.ConnectionString) { Database = _database, Pooling = false };
        await using var conn = new NpgsqlConnection(builder.ConnectionString);
        await conn.OpenAsync(TestContext.Current.CancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        return await cmd.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    public async Task<object?> ScalarAsync(string sql)
    {
        var builder = new NpgsqlConnectionStringBuilder(PgTest.ConnectionString) { Database = _database, Pooling = false };
        await using var conn = new NpgsqlConnection(builder.ConnectionString);
        await conn.OpenAsync(TestContext.Current.CancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        return await cmd.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }

    // A client with its own remote address (so every test gets its own rate-limit bucket) that sends the
    // CSRF header like the real frontend does. Cookies are not handled, tests read Set-Cookie themselves.
    public HttpClient Client(string? remoteIp = null, bool csrf = true, string? bearer = null)
    {
        var client = _factory!.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false,
            BaseAddress = new Uri("http://localhost"),
        });
        client.DefaultRequestHeaders.Add(RemoteIpHeader, remoteIp ?? RandomIp());
        if (csrf) client.DefaultRequestHeaders.Add(RequestHardening.CsrfHeaderName, RequestHardening.CsrfHeaderValue);
        if (bearer is not null) client.DefaultRequestHeaders.Authorization = new("Bearer", bearer);
        return client;
    }

    // A unique address per call (198.18.0.0/15 is reserved for benchmarking, RFC 2544); it is never a trusted proxy.
    private static int _ipCounter;
    public static string RandomIp() { var n = Interlocked.Increment(ref _ipCounter); return $"198.18.{n / 250 % 250}.{n % 250 + 1}"; }

    // Creates the first administrator through the real setup endpoint (code read from the data folder) once.
    public async Task<string> AdminTokenAsync()
    {
        await _adminLock.WaitAsync();
        try
        {
            if (_adminToken is not null) return _adminToken;
            var code = (await File.ReadAllTextAsync(Path.Combine(DataPath, SetupCodeService.FileName))).Trim();
            using var client = Client(remoteIp: "192.0.2.250");
            var response = await client.PostAsJsonAsync("/api/auth/setup",
                new { username = AdminUser, password = AdminPassword, displayName = "Root", setupCode = code }, TestContext.Current.CancellationToken);
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            return _adminToken = doc.RootElement.GetProperty("token").GetString()!;
        }
        finally { _adminLock.Release(); }
    }

    // POST /api/auth/step-up with the admin's password; returns the X-Klarix-StepUp token.
    public async Task<string> StepUpAsync(string bearer, string? password = null)
    {
        using var client = Client(bearer: bearer);
        var response = await client.PostAsJsonAsync("/api/auth/step-up", new { password = password ?? AdminPassword }, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return doc.RootElement.GetProperty("stepUpToken").GetString()!;
    }

    // Any public, non-static type of Klarix.Api works as the marker: the factory only uses it to find the assembly's entry point (Program.cs, top-level statements).
    private sealed class Factory : WebApplicationFactory<AppError>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.ConfigureTestServices(services =>
            {
                services.AddTransient<Microsoft.AspNetCore.Hosting.IStartupFilter, RemoteIpStartupFilter>();
                // The FinTS egress proxy is installed process-wide (WebRequest.DefaultWebProxy). Test apps run in
                // parallel with tests that drive libfintx directly, so they leave it out; the proxy has its own
                // tests (FinTsEgressProxyTests). The address check before every sync stays active.
                foreach (var d in services.Where(d => d.ServiceType == typeof(Microsoft.Extensions.Hosting.IHostedService) &&
                                                      d.ImplementationType == typeof(Klarix.Api.Services.FinTsEgressInstaller)).ToList())
                    services.Remove(d);
            });
        }
    }

    // TestServer has no TCP peer; this lets a test choose the connection's remote address per request, which is
    // what UseForwardedHeaders and the rate limiter look at.
    private sealed class RemoteIpStartupFilter : Microsoft.AspNetCore.Hosting.IStartupFilter
    {
        public Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> Configure(Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> next) =>
            app =>
            {
                app.Use((ctx, nextMiddleware) =>
                {
                    if (ctx.Request.Headers.TryGetValue(RemoteIpHeader, out var ip) && IPAddress.TryParse(ip.ToString(), out var parsed))
                        ctx.Connection.RemoteIpAddress = parsed;
                    return nextMiddleware(ctx);
                });
                next(app);
            };
    }
}

public static class HttpAssertions
{
    public static async Task<JsonElement> JsonAsync(this HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    // Asserts the unified error shape and returns the body.
    public static async Task<JsonElement> ShouldBeErrorAsync(this HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.JsonAsync();
        Assert.Equal(status, response.StatusCode);
        Assert.True(body.TryGetProperty("code", out var codeProperty) && body.TryGetProperty("message", out _) && body.TryGetProperty("errorId", out _),
            $"Response is not the unified error shape {{code, message, errorId}}: {(int)response.StatusCode} {response.Content.Headers.ContentType} {body.GetRawText()}");
        Assert.Equal(code, codeProperty.GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("message").GetString()));
        Assert.Matches("^[0-9A-F]{10}$", body.GetProperty("errorId").GetString()!);
        return body;
    }
}

// Default instance: no ALLOWED_HOSTS and no TRUSTED_PROXIES, i.e. a fresh Docker install without a reverse proxy.
public sealed class DefaultApp() : KlarixApp([]);

// Instance behind a reverse proxy: a host allowlist and trusted proxy addresses (one IP, one CIDR range).
public sealed class ProxiedApp() : KlarixApp(new()
{
    ["ALLOWED_HOSTS"] = "klarix.example.org,*.lan.example.net",
    ["TRUSTED_PROXIES"] = "192.0.2.5, 10.9.0.0/16",
});
