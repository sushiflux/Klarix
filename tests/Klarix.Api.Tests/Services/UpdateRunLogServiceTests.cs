using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Localization;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Klarix.Api.Versioning;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Klarix.Api.Tests.Services;

// The app's view of a run: queued, claimed, finished, abandoned; and the activity-log row after it, written once
// per run even across restarts of the app.
public sealed class UpdateRunLogServiceTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SqliteDb _db = new();
    private readonly TempDir _dir = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(UpdateTestData.Start));
    private readonly ServiceProvider _services;
    private readonly UpdateExchange _exchange;

    public UpdateRunLogServiceTests()
    {
        _exchange = UpdateTestData.Exchange(_dir.Path, _time);
        var services = new ServiceCollection();
        services.AddSingleton<IDbContextFactory<AppDbContext>>(_db.Factory);
        services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
        services.AddLogging();
        services.AddScoped<ActivityLogService>();
        _services = services.BuildServiceProvider();
    }

    public void Dispose()
    {
        _services.Dispose();
        _dir.Dispose();
        _db.Dispose();
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    // A fresh service on the same folder and database: what a restart of the app looks like.
    private UpdateRunLogService Service(CapturingLogger<UpdateRunLogService>? log = null) =>
        new(_exchange, _db.Factory, _services.GetRequiredService<IServiceScopeFactory>(), log ?? new CapturingLogger<UpdateRunLogService>());

    private List<ActivityLog> Rows()
    {
        using var db = _db.Create();
        return db.ActivityLogs.OrderBy(l => l.Id).ToList();
    }

    private string? Setting(string key)
    {
        using var db = _db.Create();
        return db.SystemSettings.Where(s => s.Key == key).Select(s => s.Value).FirstOrDefault();
    }

    // ---------- the run as the UI sees it ----------

    [Fact]
    public async Task A_request_that_waits_is_a_queued_run_with_who_asked_and_nothing_else()
    {
        _exchange.WriteRequest(UpdateTestData.Request(Now, userId: 7, userName: "pt-admin"));

        var run = await Service().GetRunAsync(UiLanguage.De);

        Assert.NotNull(run);
        Assert.Equal("queued", run.State);
        Assert.Equal(UpdateTestData.RunId, run.RunId);
        Assert.Equal(UpdateTestData.Running, run.FromVersion);
        Assert.Equal(UpdateTestData.Target, run.TargetVersion);
        Assert.Equal(new UpdateRequesterDto(7, "pt-admin"), run.RequestedBy);
        Assert.Equal(9, run.StepCount);
        Assert.Empty(run.Steps);
        Assert.Null(run.Error);
        Assert.False(run.AppOffline);
    }

    [Fact]
    public async Task Without_a_request_and_without_a_status_no_run_is_known()
    {
        Assert.Null(await Service().GetRunAsync());
    }

    [Fact]
    public async Task An_idle_status_is_no_run()
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("idle", Now));
        Assert.Null(await Service().GetRunAsync());
    }

    [Fact]
    public async Task The_status_of_the_updater_is_the_run_with_its_steps_and_the_requester_the_app_stored()
    {
        var service = Service();
        var request = UpdateTestData.Request(Now, userId: 7, userName: "pt-admin");
        await service.RememberRequesterAsync(request);
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("running", Now, appOffline: true));

        var run = (await service.GetRunAsync())!;

        Assert.Equal("running", run.State);
        Assert.Equal("backup", run.Step);
        Assert.Equal(5, run.StepIndex);
        Assert.Equal(40, run.Progress);
        Assert.True(run.AppOffline);
        Assert.Equal("preflight", run.Steps.Single().Id);
        Assert.Equal(new UpdateRequesterDto(7, "pt-admin"), run.RequestedBy);
        Assert.Null(run.Error);
    }

    [Fact]
    public async Task The_requester_is_found_again_after_a_restart_because_it_lives_in_the_database()
    {
        await Service().RememberRequesterAsync(UpdateTestData.Request(Now, userId: 7, userName: "pt-admin"));
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("succeeded", Now));

        var run = (await Service().GetRunAsync())!;   // a new instance: nothing in memory

        Assert.Equal(new UpdateRequesterDto(7, "pt-admin"), run.RequestedBy);
    }

    [Fact]
    public async Task A_run_nobody_in_this_database_asked_for_has_no_requester()
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("running", Now));
        Assert.Null((await Service().GetRunAsync())!.RequestedBy);
    }

    [Fact]
    public async Task Between_the_claim_and_the_first_status_the_run_is_still_queued_and_busy()
    {
        var service = Service();
        var request = UpdateTestData.Request(Now);
        _exchange.WriteRequest(request);
        service.RememberRequest(request);
        Assert.True(File.Exists(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName)));

        File.Delete(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName));   // the updater took it away

        Assert.Equal("queued", (await service.GetRunAsync())!.State);
        Assert.True(service.IsBusy());

        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("running", Now));
        Assert.Equal("running", (await service.GetRunAsync())!.State);
        Assert.True(service.IsBusy());
    }

    [Fact]
    public async Task A_claimed_request_whose_status_never_comes_is_reported_as_failed_after_a_minute()
    {
        var service = Service();
        var request = UpdateTestData.Request(Now, userId: 7, userName: "pt-admin");
        service.RememberRequest(request);

        Assert.True(service.IsBusy());
        _time.Advance(TimeSpan.FromSeconds(59));
        Assert.Equal("queued", (await service.GetRunAsync())!.State);
        Assert.True(await service.IsBusyAsync());

        _time.Advance(TimeSpan.FromSeconds(2));
        var run = (await service.GetRunAsync(UiLanguage.De))!;

        Assert.Equal("failed", run.State);
        Assert.Equal("update.updater_not_responding", run.Error!.Code);
        Assert.Equal(UpdateTestData.RunId, run.RunId);
        Assert.Equal(UpdateTestData.Running, run.FromVersion);
        Assert.Equal(UpdateTestData.Target, run.TargetVersion);
        Assert.Equal(new UpdateRequesterDto(7, "pt-admin"), run.RequestedBy);
        Assert.Equal(UpdateRunLogService.ErrorIdOf(UpdateTestData.RunId), run.Error.ErrorId);
        Assert.False(await service.IsBusyAsync());   // a new attempt is possible at once
    }

    [Fact]
    public async Task A_claimed_request_without_a_status_is_failed_even_when_the_status_of_a_previous_run_is_there()
    {
        const string previousRun = "11111111-2222-4333-8444-555555555555";
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("succeeded", Now, runId: previousRun));
        var service = Service();
        _time.Advance(TimeSpan.FromSeconds(5));
        service.RememberRequest(UpdateTestData.Request(Now));

        _time.Advance(TimeSpan.FromSeconds(61));
        var run = (await service.GetRunAsync())!;

        // Not the old run's "succeeded": the run the admin started failed.
        Assert.Equal("failed", run.State);
        Assert.Equal(UpdateTestData.RunId, run.RunId);
        Assert.Equal("update.updater_not_responding", run.Error!.Code);
    }

    [Fact]
    public async Task A_claimed_request_without_a_status_is_written_to_the_activity_log_once_for_the_requester()
    {
        var log = new CapturingLogger<UpdateRunLogService>();
        var service = Service(log);
        service.RememberRequest(UpdateTestData.Request(Now, userId: 7, userName: "pt-admin"));
        _time.Advance(TimeSpan.FromSeconds(61));

        await service.GetRunAsync();
        await service.ReconcileAsync();
        await service.GetRunAsync();

        var row = Assert.Single(Rows());
        Assert.Equal(LogActions.UpdateFailed, row.Action);
        Assert.Equal(LogCategories.Error, row.Category);
        Assert.Equal("update.updater_not_responding, nichts verändert", row.Detail);
        Assert.Equal(7, row.UserId);
        Assert.Equal("pt-admin", row.Username);
        Assert.Equal(UpdateTestData.RunId, Setting(UpdateRunLogService.LastLoggedRunKey));
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("Fehler-ID"));
    }

    [Fact]
    public async Task A_claimed_request_whose_status_comes_in_time_is_never_failed_nor_logged()
    {
        var service = Service();
        service.RememberRequest(UpdateTestData.Request(Now));
        _time.Advance(TimeSpan.FromSeconds(30));
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("running", Now));
        Assert.Equal("running", (await service.GetRunAsync())!.State);

        // The run takes longer than a minute: the claim is settled by the first status, not by the clock.
        _time.Advance(TimeSpan.FromMinutes(10));
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("running", Now));
        await service.ReconcileAsync();

        Assert.Equal("running", (await service.GetRunAsync())!.State);
        Assert.Empty(Rows());
    }

    [Fact]
    public async Task A_status_that_arrives_after_the_minute_but_before_the_next_look_still_settles_the_claim()
    {
        var service = Service();
        service.RememberRequest(UpdateTestData.Request(Now));
        _time.Advance(TimeSpan.FromSeconds(61));
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("running", Now));

        var run = (await service.GetRunAsync())!;

        Assert.Equal("running", run.State);
        Assert.Empty(Rows());
    }

    [Fact]
    public async Task A_new_request_after_a_failed_claim_is_a_fresh_run()
    {
        var service = Service();
        service.RememberRequest(UpdateTestData.Request(Now));
        _time.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal("failed", (await service.GetRunAsync())!.State);

        const string next = "22222222-3333-4444-8555-666666666666";
        var request = UpdateTestData.Request(Now, id: next);
        _exchange.WriteRequest(request);
        service.RememberRequest(request);

        var run = (await service.GetRunAsync())!;
        Assert.Equal("queued", run.State);
        Assert.Equal(next, run.RunId);
    }

    [Theory]
    [InlineData("running", true)]
    [InlineData("succeeded", false)]
    [InlineData("rolled_back", false)]
    [InlineData("failed", false)]
    [InlineData("idle", false)]
    public void Only_a_running_status_makes_the_app_busy(string state, bool busy)
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status(state, Now));
        Assert.Equal(busy, Service().IsBusy());
    }

    // ---------- what the updater reports becomes a text in the language of the request ----------

    [Fact]
    public async Task An_error_of_the_updater_gets_its_text_in_both_languages_with_its_params_and_a_stable_error_id()
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("rolled_back", Now, errorCode: "updater.health_timeout", errorParams: ["300"], migrationsRan: true));
        var service = Service();

        var german = (await service.GetRunAsync(UiLanguage.De))!;
        var english = (await service.GetRunAsync(UiLanguage.En))!;

        Assert.Equal("rolled_back", german.State);
        Assert.Equal("updater.health_timeout", german.Error!.Code);
        Assert.Contains("nach 300 Sekunden nicht gesund", german.Error.Message);
        Assert.Contains("not healthy after 300 seconds", english.Error!.Message);
        Assert.Equal("technical text", german.Error.Details);
        Assert.Matches("^[0-9A-F]{10}$", german.Error.ErrorId);
        Assert.Equal(german.Error.ErrorId, english.Error.ErrorId);
        Assert.Equal(UpdateRunLogService.ErrorIdOf(UpdateTestData.RunId), german.Error.ErrorId);
        Assert.NotEqual(german.Error.ErrorId, UpdateRunLogService.ErrorIdOf("11111111-2222-4333-8444-555555555555"));
        Assert.True(german.MigrationsRan);
    }

    [Fact]
    public async Task Too_few_params_never_break_the_text()
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("refused", Now, errorCode: "updater.disk_space", errorParams: ["12"]));

        var run = (await Service().GetRunAsync(UiLanguage.En))!;

        Assert.Equal("Not enough space for the backup: 12 MB needed, ? MB free. Nothing was changed.", run.Error!.Message);
    }

    [Fact]
    public async Task A_code_this_version_does_not_know_gets_the_generic_text_with_the_code()
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("failed", Now, errorCode: "updater.something_new"));
        var service = Service();

        Assert.Contains("(updater.something_new)", (await service.GetRunAsync(UiLanguage.De))!.Error!.Message);
        Assert.Contains("(updater.something_new)", (await service.GetRunAsync(UiLanguage.En))!.Error!.Message);
    }

    // ---------- a request nobody claims ----------

    [Fact]
    public async Task A_request_the_updater_does_not_take_within_60_seconds_is_withdrawn_and_reported_as_failed()
    {
        var service = Service();
        var request = UpdateTestData.Request(Now, userId: 7, userName: "pt-admin");
        _exchange.WriteRequest(request);
        service.RememberRequest(request);

        _time.Advance(TimeSpan.FromSeconds(59));
        Assert.Equal("queued", (await service.GetRunAsync())!.State);
        Assert.NotNull(_exchange.ReadPendingRequest());

        _time.Advance(TimeSpan.FromSeconds(2));
        var run = (await service.GetRunAsync(UiLanguage.De))!;

        Assert.Equal("failed", run.State);
        Assert.Equal("update.updater_not_responding", run.Error!.Code);
        Assert.Contains("nicht innerhalb von 60 Sekunden", run.Error.Message);
        Assert.Equal(UpdateTestData.RunId, run.RunId);
        Assert.Null(_exchange.ReadPendingRequest());               // the file is gone, a new attempt is possible
        Assert.False(service.IsBusy());
        _exchange.WriteRequest(UpdateTestData.Request(Now, id: "11111111-2222-4333-8444-555555555555"));
    }

    [Fact]
    public async Task The_withdrawal_is_written_to_the_activity_log_once_for_the_requester()
    {
        var service = Service();
        _exchange.WriteRequest(UpdateTestData.Request(Now, userId: 7, userName: "pt-admin"));
        _time.Advance(TimeSpan.FromSeconds(61));

        await service.GetRunAsync();
        await service.ReconcileAsync();
        await service.GetRunAsync();

        var row = Assert.Single(Rows());
        Assert.Equal(LogActions.UpdateFailed, row.Action);
        Assert.Equal(LogCategories.Error, row.Category);
        Assert.Equal("update.updater_not_responding, nichts verändert", row.Detail);
        Assert.Equal(7, row.UserId);
        Assert.Equal("pt-admin", row.Username);
        Assert.Equal(UpdateTestData.RunId, Setting(UpdateRunLogService.LastLoggedRunKey));
    }

    [Fact]
    public async Task A_foreign_file_under_the_request_name_is_withdrawn_too_without_a_row()
    {
        File.WriteAllText(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName), "not ours");
        var log = new CapturingLogger<UpdateRunLogService>();
        var service = Service(log);
        _time.Advance(TimeSpan.FromSeconds(61));

        Assert.False(await service.IsBusyAsync());

        Assert.Null(_exchange.ReadPendingRequest());
        Assert.Empty(Rows());
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("Fehler-ID"));
    }

    // ---------- the activity log after a run ----------

    [Fact]
    public async Task A_running_status_writes_nothing()
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("running", Now));
        await Service().ReconcileAsync();
        Assert.Empty(Rows());
    }

    [Fact]
    public async Task A_successful_run_is_logged_once_with_versions_duration_and_backup_for_the_requester()
    {
        var service = Service();
        await service.RememberRequesterAsync(UpdateTestData.Request(Now, userId: 7, userName: "pt-admin"));
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("succeeded", Now, backupFile: "klarix-test.dump"));

        await service.ReconcileAsync();
        await service.ReconcileAsync();

        var row = Assert.Single(Rows());
        Assert.Equal(LogActions.UpdateSucceeded, row.Action);
        Assert.Equal(LogCategories.Admin, row.Category);
        Assert.Equal($"{UpdateTestData.Running} → {UpdateTestData.Target}, Dauer 1:42, Sicherung klarix-test.dump", row.Detail);
        Assert.Equal(7, row.UserId);
        Assert.Equal("pt-admin", row.Username);
    }

    [Theory]
    [InlineData("rolled_back", true, LogActions.UpdateRolledBack, "v2099.1.5.1.1 fehlgeschlagen (updater.health_timeout), v2026.11.12.13.557 wiederhergestellt, Migrationen gelaufen: ja")]
    [InlineData("rolled_back", false, LogActions.UpdateRolledBack, "v2099.1.5.1.1 fehlgeschlagen (updater.health_timeout), v2026.11.12.13.557 wiederhergestellt, Migrationen gelaufen: nein")]
    [InlineData("interrupted", null, LogActions.UpdateRolledBack, "v2099.1.5.1.1 fehlgeschlagen (updater.health_timeout), v2026.11.12.13.557 wiederhergestellt, Migrationen gelaufen: unbekannt")]
    [InlineData("refused", null, LogActions.UpdateFailed, "updater.health_timeout, nichts verändert")]
    [InlineData("failed", null, LogActions.UpdateFailed, "updater.health_timeout, nichts verändert")]
    [InlineData("rollback_failed", null, LogActions.UpdateRollbackFailed, "updater.health_timeout, siehe Protokoll des Updaters")]
    public async Task Every_way_a_run_can_end_has_its_own_action_and_German_detail(string state, bool? migrationsRan, string action, string detail)
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status(state, Now, migrationsRan: migrationsRan));

        await Service().ReconcileAsync();

        var row = Assert.Single(Rows());
        Assert.Equal(action, row.Action);
        Assert.Equal(LogCategories.Error, row.Category);
        Assert.Equal(detail, row.Detail);
        Assert.Null(row.UserId);          // nobody in this database asked for it
        Assert.Equal("Updater", row.Username);
    }

    // The recovery left an interrupted run alone (Klarix had been changed by hand): nothing was restored, so the row
    // must not say "wiederhergestellt", and the text points to the leftovers in the updater's log.
    [Fact]
    public async Task A_skipped_recovery_is_logged_as_not_completed_and_never_as_restored()
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("interrupted", Now, errorCode: "updater.recovery_skipped", errorParams: ["installation_changed"]));
        var service = Service();

        await service.ReconcileAsync();

        var row = Assert.Single(Rows());
        Assert.Equal(LogActions.UpdateFailed, row.Action);
        Assert.Equal(LogCategories.Error, row.Category);
        Assert.Equal("v2099.1.5.1.1 nicht abgeschlossen (updater.recovery_skipped), Wiederherstellung übersprungen, nichts zurückgesetzt, Reste siehe Protokoll des Updaters", row.Detail);
        Assert.DoesNotContain("wiederhergestellt", row.Detail);

        var german = (await service.GetRunAsync(UiLanguage.De))!;
        var english = (await service.GetRunAsync(UiLanguage.En))!;
        Assert.Equal("interrupted", german.State);
        Assert.Contains("nichts zurückgesetzt", german.Error!.Message);
        Assert.Contains("(installation_changed)", german.Error.Message);
        Assert.Contains("reset nothing", english.Error!.Message);
    }

    [Fact]
    public async Task A_restart_of_the_app_does_not_write_the_run_again_but_a_new_run_is_written()
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("succeeded", Now));
        await Service().ReconcileAsync();

        await Service().ReconcileAsync();     // "restart": a new service, the same database
        await Service().ReconcileAsync();
        Assert.Single(Rows());

        var second = "11111111-2222-4333-8444-555555555555";
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("rolled_back", Now.AddHours(1), runId: second));
        await Service().ReconcileAsync();

        Assert.Equal([LogActions.UpdateSucceeded, LogActions.UpdateRolledBack], Rows().Select(r => r.Action).ToArray());
        Assert.Equal(second, Setting(UpdateRunLogService.LastLoggedRunKey));
    }

    [Fact]
    public async Task Two_reconciliations_at_the_same_time_write_one_row()
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("succeeded", Now));
        var service = Service();

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => service.ReconcileAsync()));

        Assert.Single(Rows());
    }

    [Fact]
    public async Task A_failed_run_names_its_error_id_in_the_server_log()
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("rolled_back", Now));
        var log = new CapturingLogger<UpdateRunLogService>();

        await Service(log).ReconcileAsync();

        Assert.Contains(log.Entries, e => e.Level == LogLevel.Warning &&
            e.Message.Contains("Fehler-ID " + UpdateRunLogService.ErrorIdOf(UpdateTestData.RunId)) && e.Message.Contains(UpdateTestData.RunId));
    }
}
