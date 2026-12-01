using Klarix.Api.Versioning;
using Klarix.Updater.Database;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Tests;

// A graceful stop of the updater (docker stop = SIGTERM) in the middle of a run must leave exactly what a kill at
// that point leaves: the lock, the rollback record and the "running" status. The next start's Recovery then ends
// the run in a finished, consistent state. Before, the stop released the lock on its way out, the Recovery found
// nothing, and the run stayed "running" for ever (app stopped, or the rollback leftovers kept, update.busy).
public sealed class StopDuringRunTests
{
    private const string Lock = "/state/lock";
    private const string RollbackCopy = "klarix_rollback";

    // Claims a request the way the service does and runs it until the stop arranged by the test cancels it.
    private static async Task<UpdateRequest> RunUntilStopped(Scenario s, CancellationTokenSource stop)
    {
        var request = s.Request();
        s.WriteRequest(request);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new UpdaterService(s.Services()).PollOnceAsync(stop.Token));
        s.Clock.OnDelay = null;
        s.Docker.FailOn.Clear();
        s.Db.FailOn.Clear();
        return request;
    }

    // Starts the service again; it runs until its first wait after the recovery released the lock.
    private static async Task Restart(Scenario s)
    {
        using var cts = new CancellationTokenSource();
        s.Clock.OnDelay = () => { if (!s.Fs.FileExists(Lock)) cts.Cancel(); };
        await new UpdaterService(s.Services()).RunAsync(cts.Token);
        s.Clock.OnDelay = null;
        Assert.Empty(s.InvalidStatusWrites);
    }

    // What a kill at this point leaves, and nothing more.
    private static void LeftAsAKillLeavesIt(Scenario s, UpdateRequest request, string step, string phase)
    {
        Assert.StartsWith(request.Id + "\n", s.Fs.Text(Lock));
        Assert.Equal(phase, RollbackStore.Read(s.Fs, s.Options, request.Id, out _)!.Phase);
        var status = s.PublicStatus()!;
        Assert.Equal(request.Id, status.RunId);
        Assert.Equal(RunStates.Running, status.State);
        Assert.Equal(step, status.Step);
        Assert.Equal("running", status.Steps.Single(x => x.Id == step).State);
        Assert.Equal(RunStates.Running, s.Services().Status.ReadRunStatus(request.Id)!.State);
        Assert.Contains("während des Updates", s.RunLog(request.Id));
        Assert.DoesNotContain($"Update {request.Id} beendet", s.RunLog(request.Id));
    }

    [Fact]
    public async Task Stop_during_backup_verify_is_recovered_at_the_next_start_with_the_old_version_and_unchanged_data()
    {
        var s = new Scenario();
        var rowsBefore = new Dictionary<string, long>(s.Db.Dbs["klarix"].Rows);
        using var stop = new CancellationTokenSource();
        // The stop arrives while the copy is checked: the dump is still "<name>.tmp", klarix_rollback exists.
        s.Db.FailOn["rowcounts"] = () => { stop.Cancel(); return new OperationCanceledException(stop.Token); };

        var request = await RunUntilStopped(s, stop);

        LeftAsAKillLeavesIt(s, request, StepIds.BackupVerify, RollbackPhases.Stopped);
        var dump = RollbackStore.Read(s.Fs, s.Options, request.Id, out _)!.BackupFile!;
        Assert.True(s.Fs.FileExists("/backups/" + dump + ".tmp"));
        Assert.True(s.Db.Dbs.ContainsKey(RollbackCopy));
        Assert.False(s.Docker.App().Running);
        Assert.True(s.PublicStatus()!.AppOffline);

        bool? lockDuringRecovery = null;
        s.Docker.FailOn["start"] = () => { lockDuringRecovery = s.Fs.FileExists(Lock); return null; };
        await Restart(s);

        Assert.True(lockDuringRecovery);
        Assert.False(s.Fs.FileExists(Lock));
        var status = s.PublicStatus()!;
        Assert.Equal(request.Id, status.RunId);
        Assert.Equal(RunStates.Interrupted, status.State);
        Assert.Equal(Codes.Interrupted, status.Error!.Code);
        Assert.False(status.AppOffline);
        Assert.Equal(false, status.DatabaseRestored);
        Assert.Equal("failed", status.Steps.Single(x => x.Id == StepIds.BackupVerify).State);
        Assert.Contains("Wiederherstellung startet", s.RunLog(request.Id));

        // The old container runs again on the untouched database; the run's leftovers are gone.
        Assert.True(s.Docker.App().Running);
        Assert.Equal(Scenario.AppId, s.Docker.App().Id);
        Assert.Equal(Scenario.OldImage, s.ChannelTagTarget);
        Assert.Equal(rowsBefore, s.Db.Dbs["klarix"].Rows);
        Assert.False(s.Db.Dbs.ContainsKey(RollbackCopy));
        Assert.False(s.Fs.FileExists("/backups/" + dump + ".tmp"));
        Assert.DoesNotContain(s.Db.Calls, c => c.StartsWith("swap", StringComparison.Ordinal));

        // The next install is not "busy": it runs and succeeds.
        s.Clock.UtcNow = s.Clock.UtcNow.AddMinutes(5);
        var next = s.Request();
        s.WriteRequest(next);
        var result = await new UpdaterService(s.Services()).PollOnceAsync();
        Assert.Equal(RunStates.Succeeded, result!.State);
        Assert.Equal(Scenario.NewImage, s.Docker.App().ImageId);
    }

    [Fact]
    public async Task Stop_during_health_after_the_new_version_started_is_completed_at_the_next_start()
    {
        var s = new Scenario();
        s.NewVersionMigrates();
        using var stop = new CancellationTokenSource();
        // The stop arrives while the health check of the new, already migrated version waits.
        s.Clock.OnDelay = () => { if (s.Docker.App().ImageId == Scenario.NewImage) stop.Cancel(); };

        var request = await RunUntilStopped(s, stop);

        LeftAsAKillLeavesIt(s, request, StepIds.Health, RollbackPhases.Started);
        Assert.True(s.Db.Dbs.ContainsKey(RollbackCopy));
        Assert.True(s.Docker.Tags.ContainsKey(Scenario.Repo + ":klarix-rollback"));

        bool? lockDuringRecovery = null;
        s.Db.FailOn["drop"] = () => { lockDuringRecovery ??= s.Fs.FileExists(Lock); return null; };
        await Restart(s);

        Assert.True(lockDuringRecovery);
        Assert.False(s.Fs.FileExists(Lock));
        var status = s.PublicStatus()!;
        Assert.Equal(request.Id, status.RunId);
        Assert.Equal(RunStates.Succeeded, status.State);
        Assert.Null(status.Error);
        Assert.False(status.AppOffline);
        Assert.Equal("done", status.Steps.Single(x => x.Id == StepIds.Cleanup).State);

        // The healthy new version is kept with its migrated database (never the old version on it); the success
        // cleanup ran: no rollback copy, no rollback tag, the verified dump stays with its checksum.
        Assert.Equal(Scenario.NewImage, s.Docker.App().ImageId);
        Assert.True(s.Docker.App().Running);
        Assert.Equal(Scenario.NewImage, s.ChannelTagTarget);
        Assert.Contains("20261212000000_UpdateE2eMarker", s.Db.Dbs["klarix"].Migrations);
        Assert.DoesNotContain(s.Db.Calls, c => c.StartsWith("swap", StringComparison.Ordinal));
        Assert.False(s.Db.Dbs.ContainsKey(RollbackCopy));
        Assert.False(s.Docker.Tags.ContainsKey(Scenario.Repo + ":klarix-rollback"));
        Assert.True(s.Fs.FileExists("/backups/" + status.BackupFile));
        Assert.True(s.Fs.FileExists("/backups/" + status.BackupFile + ".sha256"));
    }

    [Fact]
    public async Task Stop_during_the_recovery_keeps_the_lock_and_the_following_start_finishes_the_run()
    {
        var s = new Scenario();
        s.NewVersionMigrates();
        using var stop = new CancellationTokenSource();
        s.Clock.OnDelay = () => { if (s.Docker.App().ImageId == Scenario.NewImage) stop.Cancel(); };
        var request = await RunUntilStopped(s, stop);

        // Stopped again while the recovery checks the new version.
        using var stopRecovery = new CancellationTokenSource();
        s.Clock.OnDelay = () => stopRecovery.Cancel();
        await new UpdaterService(s.Services()).RunAsync(stopRecovery.Token);
        s.Clock.OnDelay = null;

        Assert.StartsWith(request.Id + "\n", s.Fs.Text(Lock));
        Assert.Equal(RunStates.Running, s.PublicStatus()!.State);
        Assert.True(s.Db.Dbs.ContainsKey(RollbackCopy));
        Assert.Contains("während der Wiederherstellung gestoppt", s.RunLog(request.Id));

        await Restart(s);

        Assert.False(s.Fs.FileExists(Lock));
        Assert.Equal(RunStates.Succeeded, s.PublicStatus()!.State);
        Assert.False(s.Db.Dbs.ContainsKey(RollbackCopy));
    }

    [Fact]
    public async Task A_failure_that_surfaces_during_the_stop_starts_no_way_back()
    {
        var s = new Scenario();
        using var stop = new CancellationTokenSource();
        // The stop ends the copy's check with a database error (the tool was terminated), not with a cancellation.
        s.Db.FailOn["rowcounts"] = () => { stop.Cancel(); return new DatabaseException("psql_exit_2", "terminating connection"); };

        var request = await RunUntilStopped(s, stop);

        LeftAsAKillLeavesIt(s, request, StepIds.BackupVerify, RollbackPhases.Stopped);
        Assert.DoesNotContain(s.Docker.Calls, c => c.StartsWith("start", StringComparison.Ordinal));
        Assert.DoesNotContain(s.Db.Calls, c => c.StartsWith("drop", StringComparison.Ordinal));

        await Restart(s);

        Assert.False(s.Fs.FileExists(Lock));
        Assert.Equal(RunStates.Interrupted, s.PublicStatus()!.State);
        Assert.True(s.Docker.App().Running);
        Assert.False(s.Db.Dbs.ContainsKey(RollbackCopy));
    }

    // Defence in depth: an updater build that released the lock on a stop left a "running" run without a lock.
    [Fact]
    public async Task A_running_run_without_a_lock_is_recovered_like_a_killed_one()
    {
        var s = new Scenario();
        s.NewVersionMigrates();
        using var stop = new CancellationTokenSource();
        s.Clock.OnDelay = () => { if (s.Docker.App().ImageId == Scenario.NewImage) stop.Cancel(); };
        var request = await RunUntilStopped(s, stop);
        s.Fs.DeleteFile(Lock);

        await Restart(s);

        Assert.False(s.Fs.FileExists(Lock));
        var status = s.PublicStatus()!;
        Assert.Equal(request.Id, status.RunId);
        Assert.Equal(RunStates.Succeeded, status.State);
        Assert.False(s.Db.Dbs.ContainsKey(RollbackCopy));
        Assert.Contains("keine Sperre mehr", s.RunLog(request.Id));
    }

    [Fact]
    public async Task A_running_record_older_than_the_newest_run_is_never_picked_up()
    {
        var s = new Scenario();
        var t = s.Clock.UtcNow;
        PutRecord(s, "3f0c9a52-6c0e-4a4e-9d55-000000000001", RunStates.Running, t.AddHours(-2));
        PutRecord(s, "3f0c9a52-6c0e-4a4e-9d55-000000000002", RunStates.Succeeded, t.AddHours(-1));

        await new Recovery(s.Services()).RunAsync();

        Assert.False(s.Fs.FileExists(Lock));
        Assert.Empty(s.Docker.Calls);
        Assert.Empty(s.Db.Calls);
    }

    [Fact]
    public async Task Without_a_running_record_and_without_a_lock_nothing_happens()
    {
        var s = new Scenario();
        PutRecord(s, "3f0c9a52-6c0e-4a4e-9d55-000000000002", RunStates.RolledBack, s.Clock.UtcNow.AddHours(-1));

        await new Recovery(s.Services()).RunAsync();

        Assert.False(s.Fs.FileExists(Lock));
        Assert.Empty(s.Docker.Calls);
        Assert.Empty(s.Db.Calls);
    }

    private static void PutRecord(Scenario s, string id, string state, DateTime started)
    {
        s.Fs.CreateDirectory("/state/runs/" + id);
        var status = new RunStatus(id, Scenario.OldVersion, Scenario.NewVersion, started);
        status.Begin(StepIds.Preflight, started);
        if (state != RunStates.Running)
            status.Finish(state, state == RunStates.Succeeded ? null : new UpdateRunError("updater.health_timeout", ["300"], null, null), started.AddMinutes(2));
        s.Fs.Put($"/state/runs/{id}/status.json", Serialize(status.Build(started.AddMinutes(2))));
    }
}
