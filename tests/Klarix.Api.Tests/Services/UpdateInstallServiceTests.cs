using System.Net;
using System.Text;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Klarix.Api.Tests.Versioning;
using Klarix.Api.Versioning;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Klarix.Api.Tests.Services;

// The checks of POST /api/updates/install in their fixed order, and what is
// written when all of them pass. Everything is invented: versions of the year 2099, a user "pt-admin".
[Collection(BaseDirectoryCollection.Name)]
public sealed class UpdateInstallServiceTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The running build: a nightly of 2026. The feed offers a nightly of 2099.
    private readonly BaseDirFile _version = new("version.txt", "v2026.11.12\nv2026.11.12.13.557\n");
    private readonly SqliteDb _db = new();
    private readonly TempDir _dir = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(UpdateTestData.Start));
    private readonly SyncStateService _syncs = new();

    public void Dispose()
    {
        _dir.Dispose();
        _db.Dispose();
        _version.Dispose();
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    private const string OneOffer = """
        [ { "tag_name": "v2099.1.5.1.1-nightly", "html_url": "https://github.com/sushiflux/Klarix/releases/tag/v2099.1.5.1.1-nightly", "body": "x" } ]
        """;

    private sealed class FixedFeed(string json) : IHttpClientFactory
    {
        private sealed class Handler(string json) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
        public HttpClient CreateClient(string name) => new(new Handler(json));
    }

    // A factory whose contexts fail on demand (the database goes away while a request is being written).
    private sealed class FlakyFactory(IDbContextFactory<AppDbContext> inner) : IDbContextFactory<AppDbContext>
    {
        public bool Fail { get; set; }
        public AppDbContext CreateDbContext() => Fail ? throw new InvalidOperationException("database gone") : inner.CreateDbContext();
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Fail ? throw new InvalidOperationException("database gone") : inner.CreateDbContextAsync(cancellationToken);
    }

    private sealed record Rig(UpdateInstallService Install, UpdateCheckService Checks, UpdateRunLogService Runs, UpdateExchange Exchange, FlakyFactory RunsDb);

    private Rig Build(string feed = OneOffer, string platform = "docker", string channel = "nightly", Func<string, FileStreamOptions, FileStream>? openFile = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["KLARIX_CHANNEL"] = channel,
            [UpdateExchange.DirectoryVariable] = _dir.Path,
        };
        if (platform == "docker") settings["DOTNET_RUNNING_IN_CONTAINER"] = "true";
        if (platform == "unraid") settings["HOST_OS"] = "Unraid";
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var version = new VersionService(new StubHostEnvironment(), config, NullLogger<VersionService>.Instance);
        var exchange = openFile is null
            ? new UpdateExchange(config, _time, NullLogger<UpdateExchange>.Instance)
            : new UpdateExchange(config, _time, NullLogger<UpdateExchange>.Instance) { OpenFile = openFile };
        var runsDb = new FlakyFactory(_db.Factory);
        var runs = new UpdateRunLogService(exchange, runsDb, Scopes(), NullLogger<UpdateRunLogService>.Instance);
        var checks = new UpdateCheckService(new FixedFeed(feed), _db.Factory, version, config, NullLogger<UpdateCheckService>.Instance, runs, _time);
        var activity = new ActivityLogService(_db.Factory, new HttpContextAccessor(), NullLogger<ActivityLogService>.Instance);
        var install = new UpdateInstallService(checks, exchange, runs, _syncs, activity, version, NullLogger<UpdateInstallService>.Instance);
        return new Rig(install, checks, runs, exchange, runsDb);
    }

    // The scopes the run service writes its activity-log rows in (a withdrawn request, a finished run).
    private IServiceScopeFactory Scopes() =>
        new ServiceCollection()
            .AddSingleton<IDbContextFactory<AppDbContext>>(_db.Factory)
            .AddSingleton<IHttpContextAccessor, HttpContextAccessor>()
            .AddLogging()
            .AddScoped<ActivityLogService>()
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();

    private void HeartbeatNow(bool ready = true, string? notReadyCode = null) =>
        UpdateTestData.Write(_dir.Path, UpdateTestData.Heartbeat(Now, ready, notReadyCode));

    private static UpdateInstallInput Target(bool confirm = false) => new(UpdateTestData.Target, confirm);

    private List<ActivityLog> Rows()
    {
        using var db = _db.Create();
        return db.ActivityLogs.OrderBy(l => l.Id).ToList();
    }

    private async Task<Rig> ReadyAsync(string feed = OneOffer)
    {
        var rig = Build(feed);
        HeartbeatNow();
        await rig.Checks.CheckAsync(force: true);
        return rig;
    }

    private static void AssertRefused(UpdateInstallResult result, string code, int status = 409)
    {
        Assert.Null(result.RunId);
        Assert.NotNull(result.Error);
        Assert.Equal(code, result.Error.Code);
        Assert.Equal(status, result.Error.Status);
    }

    // ---------- success ----------

    [Fact]
    public async Task When_every_check_passes_the_request_is_written_the_requester_stored_and_the_row_logged()
    {
        var rig = await ReadyAsync();

        var result = await rig.Install.RequestAsync(Target(), 7, "pt-admin");

        Assert.Null(result.Error);
        Assert.True(UpdateProtocol.IsRequestId(result.RunId));
        var parsed = UpdateProtocol.ParseRequest(File.ReadAllBytes(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName)));
        Assert.True(parsed.IsValid);
        var request = parsed.Value!;
        Assert.Equal(result.RunId, request.Id);
        Assert.Equal("update", request.Action);
        Assert.Equal(UpdateTestData.Running, request.FromVersion);
        Assert.Equal(UpdateTestData.Target, request.TargetVersion);
        Assert.Equal("nightly", request.TargetChannel);
        Assert.Equal(new UpdateRequester(7, "pt-admin"), request.RequestedBy);
        Assert.Equal(Now, request.RequestedAt);

        var row = Assert.Single(Rows());
        Assert.Equal(LogActions.UpdateRequested, row.Action);
        Assert.Equal(LogCategories.Admin, row.Category);
        Assert.Equal($"{UpdateTestData.Running} → {UpdateTestData.Target} (Kanal nightly)", row.Detail);
        Assert.Equal(7, row.UserId);
        Assert.Equal("pt-admin", row.Username);

        using var db = _db.Create();
        Assert.Contains(result.RunId!, db.SystemSettings.Single(s => s.Key == UpdateRunLogService.LastRequestKey).Value);

        var run = await rig.Runs.GetRunAsync();
        Assert.Equal("queued", run!.State);
        Assert.Equal(result.RunId, run.RunId);
    }

    [Fact]
    public async Task The_name_in_the_request_is_cleaned_and_cut_to_the_limit()
    {
        var rig = await ReadyAsync();

        var result = await rig.Install.RequestAsync(Target(), 7, "pt‮admin\n" + new string('x', 100));

        Assert.Null(result.Error);
        var name = UpdateProtocol.ParseRequest(File.ReadAllBytes(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName))).Value!.RequestedBy.UserName;
        Assert.True(name.Length <= UpdateProtocol.MaxUserNameLength);
        Assert.DoesNotContain('‮', name);
        Assert.DoesNotContain('\n', name);
    }

    // ---------- the checks, each on its own ----------

    // Windows and "other" cannot be forced here (the machine running the test decides them: /.dockerenv, the operating
    // system); the mapping is covered by UpdatePlatformTests. Unraid is chosen by HOST_OS and wins everywhere.
    [Fact]
    public async Task A_platform_that_owns_its_update_is_refused_with_the_manual_steps_hint()
    {
        var rig = Build(platform: "unraid");
        HeartbeatNow();
        await rig.Checks.CheckAsync(force: true);

        AssertRefused(await rig.Install.RequestAsync(Target(), 7, "pt-admin"), "update.platform_manual");
    }

    [Fact]
    public async Task Without_a_heartbeat_the_updater_is_unavailable()
    {
        var rig = Build();
        await rig.Checks.CheckAsync(force: true);

        var result = await rig.Install.RequestAsync(Target(), 7, "pt-admin");

        AssertRefused(result, "update.updater_unavailable");
        Assert.Contains("90 Sekunden", result.Error!.Message.In(UiLanguage.De));
        Assert.Contains("90 seconds", result.Error.Message.In(UiLanguage.En));
    }

    [Fact]
    public async Task A_folder_the_app_may_not_read_is_reported_as_its_own_case_with_the_puid_pgid_hint()
    {
        // The updater is healthy and writes its heartbeat, but the folder belongs to another user (PUID/PGID differ).
        var rig = Build(openFile: UpdateTestData.Refusing(() => true));
        await rig.Checks.CheckAsync(force: true);
        HeartbeatNow();

        var result = await rig.Install.RequestAsync(Target(), 7, "pt-admin");

        AssertRefused(result, "update.updater_unavailable");
        var german = result.Error!.Message.In(UiLanguage.De);
        var english = result.Error.Message.In(UiLanguage.En);
        Assert.Contains("PUID", german);
        Assert.Contains("PGID", german);
        Assert.Contains(".env", german);
        Assert.DoesNotContain("Lebenszeichen", german);
        Assert.Contains("PUID", english);
        Assert.Contains("PGID", english);
        Assert.Empty(Rows());   // nothing was requested, nothing logged
    }

    [Fact]
    public async Task The_status_names_the_access_problem_so_the_window_can_say_it()
    {
        var rig = Build(openFile: UpdateTestData.Refusing(() => true));
        HeartbeatNow();

        var status = await rig.Checks.GetStatusAsync();

        Assert.Equal("manual", status.Install.Mode);
        Assert.False(status.Install.Updater!.Present);
        Assert.Equal("access_denied", status.Install.Updater.Problem);
    }

    [Fact]
    public async Task Without_an_access_problem_the_status_has_no_problem_member()
    {
        var rig = Build();
        HeartbeatNow();

        var status = await rig.Checks.GetStatusAsync();

        Assert.Null(status.Install.Updater!.Problem);
        Assert.True(status.Install.Updater.Present);
    }

    [Fact]
    public async Task A_heartbeat_that_got_too_old_means_the_updater_is_unavailable()
    {
        var rig = await ReadyAsync();
        _time.Advance(TimeSpan.FromSeconds(91));

        AssertRefused(await rig.Install.RequestAsync(Target(), 7, "pt-admin"), "update.updater_unavailable");
    }

    [Fact]
    public async Task An_updater_that_is_not_ready_is_unavailable_and_says_why()
    {
        var rig = Build();
        HeartbeatNow(ready: false, notReadyCode: "updater.docker_unreachable");
        await rig.Checks.CheckAsync(force: true);

        var result = await rig.Install.RequestAsync(Target(), 7, "pt-admin");

        AssertRefused(result, "update.updater_unavailable");
        Assert.StartsWith("Der Updater ist nicht bereit: Docker ist für den Updater nicht erreichbar", result.Error!.Message.In(UiLanguage.De));
        Assert.StartsWith("The updater is not ready: Docker is not reachable for the updater", result.Error.Message.In(UiLanguage.En));
    }

    [Fact]
    public async Task An_updater_of_another_protocol_must_be_updated_first_and_the_text_names_its_version()
    {
        var rig = Build();
        var json = $$"""{ "schema": 2, "protocol": 2, "version": "v2099.2.1.0.4", "heartbeatAt": "{{UpdateTestData.Ts(Now)}}" }""";
        UpdateTestData.Write(_dir.Path, UpdateProtocol.HeartbeatFileName, Encoding.UTF8.GetBytes(json));
        await rig.Checks.CheckAsync(force: true);

        var result = await rig.Install.RequestAsync(Target(), 7, "pt-admin");

        AssertRefused(result, "update.updater_outdated");
        Assert.Contains("v2099.2.1.0.4", result.Error!.Message.In(UiLanguage.En));
        Assert.Contains("docker compose pull updater", result.Error.Message.In(UiLanguage.De));
    }

    [Fact]
    public async Task Without_a_check_result_there_is_no_current_update()
    {
        var rig = Build();
        HeartbeatNow();

        AssertRefused(await rig.Install.RequestAsync(Target(), 7, "pt-admin"), "update.not_available");
    }

    [Fact]
    public async Task A_check_result_that_is_almost_six_hours_old_is_still_current()
    {
        var rig = await ReadyAsync();
        _time.Advance(TimeSpan.FromHours(5) + TimeSpan.FromMinutes(59));
        HeartbeatNow();

        Assert.Null((await rig.Install.RequestAsync(Target(), 7, "pt-admin")).Error);
    }

    [Fact]
    public async Task A_check_result_older_than_six_hours_is_not_current()
    {
        var rig = await ReadyAsync();
        _time.Advance(TimeSpan.FromHours(6) + TimeSpan.FromSeconds(1));
        HeartbeatNow();

        AssertRefused(await rig.Install.RequestAsync(Target(), 7, "pt-admin"), "update.not_available");
    }

    [Fact]
    public async Task When_the_check_found_nothing_newer_there_is_no_update()
    {
        var rig = Build("""[ { "tag_name": "v2000.1.1.1.1-nightly" } ]""");
        HeartbeatNow();
        await rig.Checks.CheckAsync(force: true);

        AssertRefused(await rig.Install.RequestAsync(Target(), 7, "pt-admin"), "update.not_available");
    }

    [Fact]
    public async Task A_flushed_cache_means_no_current_update()
    {
        var rig = await ReadyAsync();
        rig.Checks.Flush();

        AssertRefused(await rig.Install.RequestAsync(Target(), 7, "pt-admin"), "update.not_available");
    }

    [Theory]
    [InlineData("v2099.1.5.1.2")]      // a version that is not offered
    [InlineData("v2099.1.4.1.1")]      // older than the offer
    [InlineData("v2026.11.12.13.557")] // the running one
    public async Task Only_the_current_offer_can_be_named_and_both_versions_are_in_the_text(string chosen)
    {
        var rig = await ReadyAsync();

        var result = await rig.Install.RequestAsync(new UpdateInstallInput(chosen, false), 7, "pt-admin");

        AssertRefused(result, "update.target_mismatch");
        Assert.Contains(chosen, result.Error!.Message.In(UiLanguage.De));
        Assert.Contains(UpdateTestData.Target, result.Error.Message.In(UiLanguage.De));
        Assert.False(File.Exists(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName)));
    }

    [Fact]
    public async Task A_request_that_waits_blocks_the_next_one_and_changes_nothing_in_the_file()
    {
        var rig = await ReadyAsync();
        var first = await rig.Install.RequestAsync(Target(), 7, "pt-admin");
        var bytes = File.ReadAllBytes(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName));

        AssertRefused(await rig.Install.RequestAsync(Target(), 8, "pt-other"), "update.busy");

        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName)));
        Assert.Single(Rows());       // the refused attempt wrote no row
        Assert.NotNull(first.RunId);
    }

    [Fact]
    public async Task A_run_that_is_active_blocks_a_new_request()
    {
        var rig = await ReadyAsync();
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("running", Now));

        AssertRefused(await rig.Install.RequestAsync(Target(), 7, "pt-admin"), "update.busy");
    }

    [Fact]
    public async Task A_run_that_ended_does_not_block_and_the_claim_gap_does_for_a_minute()
    {
        var rig = await ReadyAsync();
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("succeeded", Now));
        var first = await rig.Install.RequestAsync(Target(), 7, "pt-admin");
        Assert.Null(first.Error);

        File.Delete(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName));   // the updater claimed it, no status of the new run yet
        AssertRefused(await rig.Install.RequestAsync(Target(), 7, "pt-admin"), "update.busy");

        _time.Advance(TimeSpan.FromSeconds(61));
        HeartbeatNow();
        Assert.Null((await rig.Install.RequestAsync(Target(), 7, "pt-admin")).Error);
    }

    [Fact]
    public async Task A_request_nobody_claims_for_a_minute_is_withdrawn_and_a_new_attempt_works()
    {
        var rig = await ReadyAsync();
        Assert.Null((await rig.Install.RequestAsync(Target(), 7, "pt-admin")).Error);
        _time.Advance(TimeSpan.FromSeconds(61));
        HeartbeatNow();

        var again = await rig.Install.RequestAsync(Target(), 7, "pt-admin");

        Assert.Null(again.Error);
        Assert.Equal(again.RunId, UpdateProtocol.ParseRequest(File.ReadAllBytes(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName))).Value!.Id);
    }

    // ---------- a running bank sync ----------

    [Fact]
    public async Task A_running_bank_sync_needs_the_explicit_confirmation()
    {
        var rig = await ReadyAsync();
        _syncs.Create(userId: 3, connectionId: 5);

        var refused = await rig.Install.RequestAsync(Target(), 7, "pt-admin");

        AssertRefused(refused, "update.running_work");
        Assert.Equal("Eine Bankabfrage läuft gerade. Beim Aktualisieren wird sie abgebrochen.", refused.Error!.Message.In(UiLanguage.De));
        Assert.Equal("A bank sync is running. Updating cancels it.", refused.Error.Message.In(UiLanguage.En));
        Assert.False(File.Exists(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName)));
        Assert.Empty(Rows());

        var confirmed = await rig.Install.RequestAsync(Target(confirm: true), 7, "pt-admin");
        Assert.Null(confirmed.Error);
        Assert.True(File.Exists(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName)));
    }

    [Fact]
    public async Task Several_bank_syncs_are_counted_and_one_waiting_for_its_TAN_is_still_running()
    {
        var rig = await ReadyAsync();
        _syncs.Create(3, 5);
        _syncs.Create(4, 6).State.Status = "TanRequired";
        _syncs.Create(5, 7).State.Status = "Success";   // finished: does not count
        _syncs.Create(6, 8).State.Status = "Error";

        var refused = await rig.Install.RequestAsync(Target(), 7, "pt-admin");

        AssertRefused(refused, "update.running_work");
        Assert.Equal("2 Bankabfragen laufen gerade. Beim Aktualisieren werden sie abgebrochen.", refused.Error!.Message.In(UiLanguage.De));
        Assert.Equal("2 bank syncs are running. Updating cancels them.", refused.Error.Message.In(UiLanguage.En));
    }

    [Fact]
    public async Task Finished_bank_syncs_do_not_matter()
    {
        var rig = await ReadyAsync();
        _syncs.Create(3, 5).State.Status = "Success";
        _syncs.Create(4, 6).State.Status = "Error";

        Assert.Null((await rig.Install.RequestAsync(Target(), 7, "pt-admin")).Error);
    }

    // ---------- the order of the checks ----------

    [Fact]
    public async Task The_checks_answer_in_the_order_of_the_contract()
    {
        // Everything is wrong at once: wrong platform, no updater, no offer, wrong target, busy, running work.
        var rig = Build(platform: "unraid");
        _syncs.Create(3, 5);
        var wrong = new UpdateInstallInput("v2099.9.9.9.9", false);

        AssertRefused(await rig.Install.RequestAsync(wrong, 7, "pt-admin"), "update.platform_manual");

        rig = Build();   // docker, but no heartbeat
        AssertRefused(await rig.Install.RequestAsync(wrong, 7, "pt-admin"), "update.updater_unavailable");

        HeartbeatNow();  // the updater is there, but nothing was checked
        AssertRefused(await rig.Install.RequestAsync(wrong, 7, "pt-admin"), "update.not_available");

        await rig.Checks.CheckAsync(force: true);   // an offer, but the wrong target
        AssertRefused(await rig.Install.RequestAsync(wrong, 7, "pt-admin"), "update.target_mismatch");

        // the right target: a request lies in the folder (busy) before the running sync is looked at
        rig.Exchange.WriteRequest(UpdateTestData.Request(Now));
        AssertRefused(await rig.Install.RequestAsync(Target(), 7, "pt-admin"), "update.busy");
        File.Delete(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName));
        AssertRefused(await rig.Install.RequestAsync(Target(), 7, "pt-admin"), "update.running_work");
        Assert.Empty(Rows());
    }

    // ---------- when the request cannot be handed over ----------

    [Fact]
    public async Task When_the_request_cannot_be_stored_the_answer_is_a_500_with_an_error_id_in_the_text_and_no_file()
    {
        var rig = await ReadyAsync();
        rig.RunsDb.Fail = true;

        var result = await rig.Install.RequestAsync(Target(), 7, "pt-admin");

        Assert.Null(result.RunId);
        Assert.Equal(500, result.Error!.Status);
        Assert.Equal("update.request_failed", result.Error.Code);
        Assert.Matches("^[0-9A-F]{10}$", result.ErrorId!);
        Assert.Contains(result.ErrorId!, result.Error.Message.In(UiLanguage.De));
        Assert.Contains(result.ErrorId!, result.Error.Message.In(UiLanguage.En));
        Assert.DoesNotContain("database gone", result.Error.Message.In(UiLanguage.De));   // the raw text stays in the server log
        Assert.False(File.Exists(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName)));
        Assert.Equal([LogActions.UpdateRequested, LogActions.UpdateFailed], Rows().Select(r => r.Action).ToArray());
    }

    [Fact]
    public async Task Two_requests_at_the_same_moment_make_one_run()
    {
        var rig = await ReadyAsync();

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => rig.Install.RequestAsync(Target(), 7 + i, "pt-admin")));

        Assert.Single(results, r => r.Error is null);
        Assert.All(results.Where(r => r.Error is not null), r => Assert.Equal("update.busy", r.Error!.Code));
        Assert.Single(Rows(), r => r.Action == LogActions.UpdateRequested);
    }
}
