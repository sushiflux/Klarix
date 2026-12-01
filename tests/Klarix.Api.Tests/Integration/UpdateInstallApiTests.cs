using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Klarix.Api.Services;
using Klarix.Api.Tests.Services;
using Klarix.Api.Tests.Support;
using Klarix.Api.Versioning;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Klarix.Api.Tests.Integration;

// A release source on a loopback port, so the real app can check for updates without GitHub.
public sealed class FakeReleaseFeed : IAsyncDisposable
{
    private readonly WebApplication _app;
    public int Port { get; }
    public string Json { get; set; } = "[]";

    private FakeReleaseFeed(WebApplication app, int port) { _app = app; Port = port; }

    public static async Task<FakeReleaseFeed> StartAsync(string json)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        FakeReleaseFeed? feed = null;
        app.MapGet("/repos/{owner}/{repo}/releases", () => Results.Text(feed!.Json, "application/json"));
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        feed = new FakeReleaseFeed(app, new Uri(address).Port) { Json = json };
        return feed;
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}

// The real app as a Docker installation on the nightly channel with an update folder of its own and a release
// source that offers a nightly of the year 2099. Every test gets its own instance: the state of a run lives in memory.
public sealed class UpdateInstallApp : KlarixApp
{
    public const string Offer = "v2099.1.5.1.1";
    public TempDir UpdateDir { get; }
    public FakeReleaseFeed Feed { get; }

    private sealed record Setup(TempDir Dir, FakeReleaseFeed Feed, Dictionary<string, string> Settings);

    private static Setup Prepare()
    {
        var dir = new TempDir();
        var feed = FakeReleaseFeed.StartAsync(
            """[ { "tag_name": "v2099.1.5.1.1-nightly", "published_at": "2099-01-05T10:00:00Z", "body": "## English\n\n### Dashboard\n- ✨ **New:** Invented feature.\n\n---\n\n## Deutsch\n\n### Dashboard\n- ✨ **Neu:** Erfundene Funktion.\n" } ]""")
            .GetAwaiter().GetResult();
        return new Setup(dir, feed, new Dictionary<string, string>
        {
            ["KLARIX_CHANNEL"] = "nightly",
            ["UPDATE_API_BASE"] = $"http://127.0.0.1:{feed.Port}",
            [UpdateExchange.DirectoryVariable] = dir.Path,
            ["DOTNET_RUNNING_IN_CONTAINER"] = "true",
        });
    }

    public UpdateInstallApp() : this(Prepare()) { }

    private UpdateInstallApp(Setup setup) : base(setup.Settings)
    {
        UpdateDir = setup.Dir;
        Feed = setup.Feed;
    }

    public string FolderFile(string name) => Path.Combine(UpdateDir.Path, name);
    public string RunningVersion => Services.GetRequiredService<VersionService>().EntryVersion;
}

// POST /api/updates/install and the endpoints around it, through the real pipeline: authorization, CSRF header, step-up,
// rate limit, the order of the checks, the request file and the run.
public sealed class UpdateInstallApiTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly UpdateInstallApp _app = new();

    public ValueTask InitializeAsync() => _app.InitializeAsync();

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _app.Feed.DisposeAsync();
        _app.UpdateDir.Dispose();
    }

    private void FreshHeartbeat(bool ready = true) =>
        UpdateTestData.Write(_app.UpdateDir.Path, UpdateTestData.Heartbeat(DateTime.UtcNow, ready, ready ? null : "updater.docker_unreachable"));

    private async Task<HttpResponseMessage> CheckAsync(string admin)
    {
        using var client = _app.Client(bearer: admin);
        return await client.PostAsync("/api/updates/check", null, Ct);
    }

    private async Task<HttpResponseMessage> InstallAsync(string admin, object? body, bool stepUp = true, string? ip = null, bool csrf = true, string? language = null)
    {
        using var client = _app.Client(remoteIp: ip, bearer: admin, csrf: csrf);
        if (stepUp) client.DefaultRequestHeaders.Add("X-Klarix-StepUp", await _app.StepUpAsync(admin));
        if (language is not null) client.DefaultRequestHeaders.Add("Accept-Language", language);
        return await client.PostAsJsonAsync("/api/updates/install", body, Ct);
    }

    private static object Body(bool? confirm = null) =>
        confirm is null ? new { targetVersion = UpdateInstallApp.Offer } : new { targetVersion = UpdateInstallApp.Offer, confirmRunningWork = confirm };

    // ---------- who may ----------

    [Fact]
    public async Task Nobody_without_sign_in_and_no_normal_user_may_use_any_of_the_endpoints()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        await ApiHelpers.CreateUserAsync(_app, admin, "pt-anna");
        var user = (await ApiHelpers.LoginAsync(_app, "pt-anna")).Token;

        foreach (var (method, url) in new[]
                 {
                     ("GET", "/api/updates"), ("POST", "/api/updates/check"), ("POST", "/api/updates/install"),
                     ("GET", "/api/updates/run"), ("GET", $"/api/updates/run/{UpdateTestData.RunId}/log"),
                 })
        {
            using var anonymous = _app.Client();
            using var anonymousRequest = new HttpRequestMessage(new HttpMethod(method), url);
            await (await anonymous.SendAsync(anonymousRequest, Ct)).ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");

            using var normal = _app.Client(bearer: user);
            using var normalRequest = new HttpRequestMessage(new HttpMethod(method), url);
            await (await normal.SendAsync(normalRequest, Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.admin_required");
        }
    }

    [Fact]
    public async Task The_install_needs_the_csrf_header_and_the_step_up_token()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        FreshHeartbeat();
        await CheckAsync(admin);

        await (await InstallAsync(admin, Body(), csrf: false)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "csrf_header_missing");
        await (await InstallAsync(admin, Body(), stepUp: false)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.step_up_required");
        Assert.False(File.Exists(_app.FolderFile(UpdateProtocol.RequestFileName)));
    }

    [Fact]
    public async Task A_step_up_token_of_another_account_does_not_count()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        await ApiHelpers.CreateUserAsync(_app, admin, "pt-second", role: "Administrator");
        var second = await ApiHelpers.LoginAsync(_app, "pt-second");
        var secondStepUp = await _app.StepUpAsync(second.Token, ApiHelpers.UserPassword);

        using var client = _app.Client(bearer: admin);
        client.DefaultRequestHeaders.Add("X-Klarix-StepUp", secondStepUp);
        var response = await client.PostAsJsonAsync("/api/updates/install", Body(), Ct);

        await response.ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.step_up_required");
    }

    [Fact]
    public async Task The_install_shares_the_sensitive_rate_limit_and_answers_429_when_it_is_used_up()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        const string ip = "198.51.100.77";

        HttpResponseMessage last = null!;
        for (var i = 0; i < 11; i++) last = await InstallAsync(admin, Body(), stepUp: false, ip: ip);

        await last.ShouldBeErrorAsync(HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.True(last.Headers.Contains("Retry-After"));
    }

    // ---------- the order: authorization, step-up, then the shape of the body, then the server's own checks ----------

    [Fact]
    public async Task A_bad_body_without_step_up_is_a_403_not_a_400()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();

        await (await InstallAsync(admin, new { targetVersion = "nonsense" }, stepUp: false)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.step_up_required");
    }

    [Theory]
    [InlineData("""{ }""", "targetVersion")]
    [InlineData("""{ "targetVersion": null }""", "targetVersion")]
    [InlineData("""{ "targetVersion": 5 }""", "targetVersion")]
    [InlineData("""{ "targetVersion": "v2099.1.5.1.1-nightly" }""", "targetVersion")]   // a tag, not a version
    [InlineData("""{ "targetVersion": "v2099.1.5.1.1; rm -rf /" }""", "targetVersion")]
    [InlineData("""{ "targetVersion": "../../etc/passwd" }""", "targetVersion")]
    [InlineData("""{ "targetVersion": "v2099.01.5.1.1" }""", "targetVersion")]
    [InlineData("""{ "targetVersion": "v2099.1.5.1.1", "confirmRunningWork": "yes" }""", "confirmRunningWork")]
    [InlineData("""{ "targetVersion": "v2099.1.5.1.1", "confirmRunningWork": 1 }""", "confirmRunningWork")]
    public async Task A_target_that_is_no_version_and_a_confirmation_that_is_no_boolean_are_validation_errors(string json, string field)
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        using var client = _app.Client(bearer: admin);
        client.DefaultRequestHeaders.Add("X-Klarix-StepUp", await _app.StepUpAsync(admin));

        var response = await client.PostAsync("/api/updates/install", new StringContent(json, Encoding.UTF8, "application/json"), Ct);

        var body = await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed");
        Assert.True(body.GetProperty("fields").TryGetProperty(field, out var text));
        Assert.False(string.IsNullOrWhiteSpace(text.GetString()));
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("[]")]
    [InlineData("\"v2099.1.5.1.1\"")]
    [InlineData("")]
    public async Task A_body_that_is_not_a_json_object_is_a_400(string content)
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        using var client = _app.Client(bearer: admin);
        client.DefaultRequestHeaders.Add("X-Klarix-StepUp", await _app.StepUpAsync(admin));

        var response = await client.PostAsync("/api/updates/install", new StringContent(content, Encoding.UTF8, "application/json"), Ct);

        await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "bad_request");
    }

    [Fact]
    public async Task A_body_over_4_KB_is_refused_without_being_parsed()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        using var client = _app.Client(bearer: admin);
        client.DefaultRequestHeaders.Add("X-Klarix-StepUp", await _app.StepUpAsync(admin));
        var huge = "{\"targetVersion\":\"v2099.1.5.1.1\",\"pad\":\"" + new string('x', 5000) + "\"}";

        var response = await client.PostAsync("/api/updates/install", new StringContent(huge, Encoding.UTF8, "application/json"), Ct);

        await response.ShouldBeErrorAsync(HttpStatusCode.RequestEntityTooLarge, "payload_too_large");
    }

    // ---------- the checks of the server ----------

    [Fact]
    public async Task Without_an_updater_the_answer_says_so_in_the_language_of_the_request()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();

        var german = await (await InstallAsync(admin, Body())).ShouldBeErrorAsync(HttpStatusCode.Conflict, "update.updater_unavailable");
        var english = await (await InstallAsync(admin, Body(), language: "en")).ShouldBeErrorAsync(HttpStatusCode.Conflict, "update.updater_unavailable");

        Assert.Contains("kein Lebenszeichen", german.GetProperty("message").GetString());
        Assert.Contains("no sign of life", english.GetProperty("message").GetString());
    }

    [Fact]
    public async Task An_updater_that_is_not_ready_and_one_with_another_protocol_are_told_apart()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();

        FreshHeartbeat(ready: false);
        var notReady = await (await InstallAsync(admin, Body())).ShouldBeErrorAsync(HttpStatusCode.Conflict, "update.updater_unavailable");
        Assert.Contains("nicht bereit", notReady.GetProperty("message").GetString());

        var json = $$"""{ "schema": 2, "protocol": 2, "version": "v2099.2.1.0.4", "heartbeatAt": "{{UpdateTestData.Ts(DateTime.UtcNow)}}" }""";
        UpdateTestData.Write(_app.UpdateDir.Path, UpdateProtocol.HeartbeatFileName, Encoding.UTF8.GetBytes(json));
        await (await InstallAsync(admin, Body())).ShouldBeErrorAsync(HttpStatusCode.Conflict, "update.updater_outdated");
    }

    [Fact]
    public async Task Without_a_check_there_is_no_current_update_and_the_wrong_target_is_a_mismatch()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        FreshHeartbeat();

        await (await InstallAsync(admin, Body())).ShouldBeErrorAsync(HttpStatusCode.Conflict, "update.not_available");

        await CheckAsync(admin);
        var mismatch = await (await InstallAsync(admin, new { targetVersion = "v2099.1.5.1.2" })).ShouldBeErrorAsync(HttpStatusCode.Conflict, "update.target_mismatch");
        Assert.Contains("v2099.1.5.1.2", mismatch.GetProperty("message").GetString());
        Assert.Contains(UpdateInstallApp.Offer, mismatch.GetProperty("message").GetString());
        Assert.False(File.Exists(_app.FolderFile(UpdateProtocol.RequestFileName)));
    }

    // ---------- the whole way ----------

    [Fact]
    public async Task The_status_offers_one_click_once_the_updater_is_there_and_the_install_makes_a_queued_run()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();

        using (var before = _app.Client(bearer: admin))
        {
            var manual = await (await before.GetAsync("/api/updates", Ct)).JsonAsync();
            Assert.Equal("manual", manual.GetProperty("install").GetProperty("mode").GetString());
            Assert.False(manual.GetProperty("install").GetProperty("updater").GetProperty("present").GetBoolean());
            Assert.Equal("start", manual.GetProperty("checkFrequency").GetString());
            Assert.Equal(HttpStatusCode.NoContent, (await before.GetAsync("/api/updates/run", Ct)).StatusCode);
        }

        FreshHeartbeat();
        var status = await (await CheckAsync(admin)).JsonAsync();
        Assert.Equal("update_available", status.GetProperty("status").GetString());
        Assert.Equal("one_click", status.GetProperty("install").GetProperty("mode").GetString());
        var updater = status.GetProperty("install").GetProperty("updater");
        Assert.True(updater.GetProperty("present").GetBoolean());
        Assert.True(updater.GetProperty("protocolOk").GetBoolean());
        Assert.True(updater.GetProperty("ready").GetBoolean());
        Assert.Equal("v2099.1.5.1.1", updater.GetProperty("version").GetString());
        Assert.Equal(UpdateInstallApp.Offer, status.GetProperty("latest").GetProperty("version").GetString());
        var entry = status.GetProperty("latest").GetProperty("entries").EnumerateArray().Single();
        Assert.Equal(UpdateInstallApp.Offer, entry.GetProperty("version").GetString());
        Assert.Equal("Invented feature.", entry.GetProperty("content").GetProperty("en").GetProperty("areas")[0].GetProperty("lines")[0].GetProperty("text").GetString());

        var response = await InstallAsync(admin, Body(confirm: false));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var runId = (await response.JsonAsync()).GetProperty("runId").GetString()!;
        Assert.True(UpdateProtocol.IsRequestId(runId));

        // the request file: strict layout, the offer of the server, the requester from the token, nobody else may read it (Unix)
        var path = _app.FolderFile(UpdateProtocol.RequestFileName);
        var request = UpdateProtocol.ParseRequest(File.ReadAllBytes(path)).Value!;
        Assert.Equal(runId, request.Id);
        Assert.Equal(_app.RunningVersion, request.FromVersion);
        Assert.Equal(UpdateInstallApp.Offer, request.TargetVersion);
        Assert.Equal("nightly", request.TargetChannel);
        Assert.Equal(KlarixApp.AdminUser, request.RequestedBy.UserName);
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        Assert.Empty(Directory.GetFiles(_app.UpdateDir.Path, "*.tmp"));

        // the run is queued and shown both ways
        using var client = _app.Client(bearer: admin);
        var run = await (await client.GetAsync("/api/updates/run", Ct)).JsonAsync();
        Assert.Equal("queued", run.GetProperty("state").GetString());
        Assert.Equal(runId, run.GetProperty("runId").GetString());
        Assert.Equal(KlarixApp.AdminUser, run.GetProperty("requestedBy").GetProperty("userName").GetString());
        var inStatus = await (await client.GetAsync("/api/updates", Ct)).JsonAsync();
        Assert.Equal(runId, inStatus.GetProperty("install").GetProperty("run").GetProperty("runId").GetString());

        // a second request is busy and changes nothing
        var before2 = File.ReadAllBytes(path);
        await (await InstallAsync(admin, Body())).ShouldBeErrorAsync(HttpStatusCode.Conflict, "update.busy");
        Assert.Equal(before2, File.ReadAllBytes(path));

        // the audit row is in the database
        Assert.Equal(1L, await _app.ScalarAsync("SELECT COUNT(*) FROM \"ActivityLogs\" WHERE \"Action\" = 'UpdateRequested'"));
        Assert.Equal($"{_app.RunningVersion} → {UpdateInstallApp.Offer} (Kanal nightly)",
            await _app.ScalarAsync("SELECT \"Detail\" FROM \"ActivityLogs\" WHERE \"Action\" = 'UpdateRequested'"));
    }

    [Fact]
    public async Task The_updater_takes_the_request_runs_and_ends_and_the_app_logs_the_end_once()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        FreshHeartbeat();
        await CheckAsync(admin);
        var runId = (await (await InstallAsync(admin, Body())).JsonAsync()).GetProperty("runId").GetString()!;
        using var client = _app.Client(bearer: admin);

        // the updater claims the request and reports its first status
        File.Delete(_app.FolderFile(UpdateProtocol.RequestFileName));
        Assert.Equal("queued", (await (await client.GetAsync("/api/updates/run", Ct)).JsonAsync()).GetProperty("state").GetString());
        UpdateTestData.Write(_app.UpdateDir.Path, UpdateTestData.Status("running", DateTime.UtcNow, runId, appOffline: true));
        var running = await (await client.GetAsync("/api/updates/run", Ct)).JsonAsync();
        Assert.Equal("running", running.GetProperty("state").GetString());
        Assert.True(running.GetProperty("appOffline").GetBoolean());
        await (await InstallAsync(admin, Body())).ShouldBeErrorAsync(HttpStatusCode.Conflict, "update.busy");

        // it ends in a rollback: the message is the app's, in the language of the request
        UpdateTestData.Write(_app.UpdateDir.Path, UpdateTestData.Status("rolled_back", DateTime.UtcNow, runId, "updater.health_timeout", ["300"], migrationsRan: true));
        client.DefaultRequestHeaders.Add("Accept-Language", "en");
        var ended = await (await client.GetAsync("/api/updates/run", Ct)).JsonAsync();
        Assert.Equal("rolled_back", ended.GetProperty("state").GetString());
        var error = ended.GetProperty("error");
        Assert.Equal("updater.health_timeout", error.GetProperty("code").GetString());
        Assert.Contains("not healthy after 300 seconds", error.GetProperty("message").GetString());
        Assert.Equal("technical text", error.GetProperty("details").GetString());
        Assert.Matches("^[0-9A-F]{10}$", error.GetProperty("errorId").GetString()!);

        // the app writes the end once, however often it looks
        var runs = _app.Services.GetRequiredService<UpdateRunLogService>();
        await runs.ReconcileAsync();
        await runs.ReconcileAsync();
        Assert.Equal(1L, await _app.ScalarAsync("SELECT COUNT(*) FROM \"ActivityLogs\" WHERE \"Action\" = 'UpdateRolledBack'"));
        Assert.Equal(runId, await _app.ScalarAsync("SELECT \"Value\" FROM \"SystemSettings\" WHERE \"Key\" = 'update.lastLoggedRunId'"));
        Assert.Equal(KlarixApp.AdminUser, await _app.ScalarAsync("SELECT \"Username\" FROM \"ActivityLogs\" WHERE \"Action\" = 'UpdateRolledBack'"));

        // the run is over: a new request is possible again
        FreshHeartbeat();
        await CheckAsync(admin);
        Assert.Equal(HttpStatusCode.Accepted, (await InstallAsync(admin, Body())).StatusCode);
    }

    [Fact]
    public async Task A_running_bank_sync_needs_the_confirmation_over_the_wire()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        FreshHeartbeat();
        await CheckAsync(admin);
        _app.Services.GetRequiredService<SyncStateService>().Create(userId: 1, connectionId: 1);

        var refused = await (await InstallAsync(admin, Body(), language: "en")).ShouldBeErrorAsync(HttpStatusCode.Conflict, "update.running_work");
        Assert.Equal("A bank sync is running. Updating cancels it.", refused.GetProperty("message").GetString());
        Assert.False(File.Exists(_app.FolderFile(UpdateProtocol.RequestFileName)));

        Assert.Equal(HttpStatusCode.Accepted, (await InstallAsync(admin, Body(confirm: true))).StatusCode);
    }

    // ---------- the log of a run ----------

    [Fact]
    public async Task The_log_of_a_run_is_plain_text_and_everything_else_is_a_404_in_the_error_shape()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        Directory.CreateDirectory(_app.FolderFile(UpdateProtocol.RunsDirectoryName));
        File.WriteAllText(_app.FolderFile($"{UpdateProtocol.RunsDirectoryName}/{UpdateTestData.RunId}.log"), "Schritt 1: preflight\nSchritt 2: pull\n");
        using var client = _app.Client(bearer: admin);

        var ok = await client.GetAsync($"/api/updates/run/{UpdateTestData.RunId}/log", Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.StartsWith("text/plain", ok.Content.Headers.ContentType!.ToString());
        Assert.Equal("Schritt 1: preflight\nSchritt 2: pull\n", await ok.Content.ReadAsStringAsync(Ct));
        Assert.Contains("no-store", ok.Headers.CacheControl!.ToString());

        await (await client.GetAsync("/api/updates/run/11111111-2222-4333-8444-555555555555/log", Ct)).ShouldBeErrorAsync(HttpStatusCode.NotFound, "not_found");
        await (await client.GetAsync("/api/updates/run/not-an-id/log", Ct)).ShouldBeErrorAsync(HttpStatusCode.NotFound, "not_found");
        await (await client.GetAsync("/api/updates/run/..%2Fstatus/log", Ct)).ShouldBeErrorAsync(HttpStatusCode.NotFound, "not_found");
    }

    // ---------- every new text exists in both languages over the wire ----------

    [Fact]
    public async Task The_status_answer_is_valid_json_with_the_documented_members_and_no_null_members()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        FreshHeartbeat();
        using var client = _app.Client(bearer: admin);

        var raw = await (await CheckAsync(admin)).Content.ReadAsStringAsync(Ct);

        Assert.DoesNotContain(": null", raw.Replace(" ", ""), StringComparison.Ordinal);
        Assert.DoesNotContain(":null", raw.Replace(" ", ""), StringComparison.Ordinal);
        using var doc = JsonDocument.Parse(raw);
        foreach (var name in new[] { "status", "currentVersion", "currentDisplay", "currentChannel", "checkChannel", "checkFrequency", "checking", "updateAvailable", "platform", "image", "imageTag", "install" })
            Assert.True(doc.RootElement.TryGetProperty(name, out _), name);
        Assert.Equal("docker", doc.RootElement.GetProperty("platform").GetString());
        Assert.Equal("nightly", doc.RootElement.GetProperty("checkChannel").GetString());
        Assert.False(doc.RootElement.TryGetProperty("updateCheckEnabled", out _));
    }
}
