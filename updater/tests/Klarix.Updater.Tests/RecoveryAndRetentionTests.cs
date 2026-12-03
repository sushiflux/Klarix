using System.Text;
using Klarix.Api.Versioning;
using Klarix.Updater.Database;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Tests;

// Plan D5.11: a lock found at start means the updater died mid-run; the state from before the update comes
// back (or a healthy new version is kept), and the run ends "interrupted".
public sealed class RecoveryTests
{
    private const string RunId = "3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11";
    internal const string Backup = "klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-140500.db";
    private const string Failed = "klarix.db.failed-20261201140500";

    // The record a run of protocol 2 writes for this scenario.
    internal static RollbackState Record(Scenario s, string phase, string? backupFile) =>
        new(RollbackState.CurrentSchema, RunId, phase, "klarix", "klarix", "/project", ["/project/compose.yaml"], Scenario.Repo, "nightly",
            Scenario.OldImage, Scenario.NewImage, Scenario.AppId, Scenario.DataMount, Scenario.BackupsMount, Scenario.HelperUser, Scenario.SelfImage,
            backupFile, Scenario.OldVersion, Scenario.NewVersion, "nightly", "nightly",
            ["20261101000000_Initial", "20261120000000_Budgets"], FakeDataStore.HashOf(s.Original()), s.Clock.UtcNow);

    // A run that got as far as `phase`: lock, request copy, running status, rollback record, and the
    // matching state of containers, tags, klarix.db and the backup folder.
    private static Scenario Interrupted(string? phase, bool newRunning = false, bool newMigrated = false)
    {
        var s = new Scenario();
        var request = s.Request(RunId);
        s.Fs.CreateDirectory("/state/runs/" + RunId);
        s.Fs.Put($"/state/runs/{RunId}/request.json", Serialize(request));
        s.Fs.Put("/state/lock", RunId + "\n2026-12-01T14:05:00Z\n");
        var status = new RunStatus(RunId, Scenario.OldVersion, Scenario.NewVersion, s.Clock.UtcNow);
        status.Begin(StepIds.Preflight, s.Clock.UtcNow);
        s.Fs.Put($"/state/runs/{RunId}/status.json", Serialize(status.Build(s.Clock.UtcNow)));
        if (phase is null) return s;

        s.Docker.Images[Scenario.NewImage] = Scenario.Image(Scenario.NewImage, Scenario.NewVersion, Scenario.NewDigest);
        s.Docker.App().Running = false;
        var verified = phase is RollbackPhases.Verified or RollbackPhases.Starting or RollbackPhases.Started;
        if (verified) s.Data.PutVerifiedBackup(Backup, s.Original());
        if (phase is RollbackPhases.Started)
        {
            s.Docker.Tags[Scenario.Repo + ":klarix-rollback"] = Scenario.OldImage;
            s.Docker.Tags[Scenario.Repo + ":nightly"] = Scenario.NewImage;
            if (newMigrated) s.NewVersionMigrates();
            s.Docker.ComposeUpAsync(new("klarix", "/project", ["/project/compose.yaml"], []), "klarix").GetAwaiter().GetResult();
            s.Docker.OnComposeUp = null;
            s.Docker.App().Running = newRunning;
            s.Docker.Calls.Clear();
        }
        RollbackStore.Write(s.Fs, s.Options, Record(s, phase, verified ? Backup : null));
        return s;
    }

    private static async Task<UpdateRunStatus> Recover(Scenario s)
    {
        await new Recovery(s.Services()).RunAsync();
        Assert.False(s.Fs.FileExists("/state/lock"));
        Assert.Empty(s.InvalidStatusWrites);
        return s.PublicStatus()!;
    }

    [Fact]
    public async Task Stale_lock_before_the_stop_ends_interrupted_without_change()
    {
        var s = Interrupted(null);
        var status = await Recover(s);
        Assert.Equal(RunStates.Interrupted, status.State);
        Assert.Equal(Codes.Interrupted, status.Error!.Code);
        Assert.Empty(s.Docker.Calls);
        Assert.Empty(s.Data.Calls);
        Assert.Contains("Wiederherstellung", s.RunLog(RunId));
    }

    [Fact]
    public async Task Interrupted_after_the_verification_starts_the_old_container_and_leaves_klarix_db_alone()
    {
        var s = Interrupted(RollbackPhases.Verified);
        var status = await Recover(s);
        Assert.Equal(RunStates.Interrupted, status.State);
        Assert.Equal(false, status.DatabaseRestored);
        Assert.True(s.Docker.App().Running);
        Assert.Equal(Scenario.AppId, s.Docker.App().Id);
        Assert.DoesNotContain(s.Data.Calls, c => c.StartsWith("restore", StringComparison.Ordinal));
        Assert.Empty(s.Data.Failed);
        // The verified backup of the interrupted run stays (the retention removes it after the next success).
        Assert.True(s.Fs.FileExists("/backups/" + Backup + ".sha256"));
    }

    [Fact]
    public async Task A_helper_left_by_the_stopped_updater_is_settled_before_anything_is_judged()
    {
        var s = Interrupted(RollbackPhases.Started, newRunning: false);
        await Recover(s);
        var settle = s.Data.Calls.IndexOf("settle klarix");
        Assert.Equal(0, settle);
        Assert.True(s.Data.Calls.IndexOf(s.Data.Calls.First(c => c.StartsWith("restore", StringComparison.Ordinal))) > settle);
    }

    [Fact]
    public async Task Interrupted_after_start_with_unhealthy_new_version_rolls_back_with_database()
    {
        var s = Interrupted(RollbackPhases.Started, newRunning: true, newMigrated: true);
        s.Probe.Unhealthy.Add(Scenario.NewImage);
        var status = await Recover(s);
        Assert.Equal(RunStates.Interrupted, status.State);
        Assert.Equal(Codes.Interrupted, status.Error!.Code);
        Assert.Equal(true, status.DatabaseRestored);
        Assert.Equal(true, status.MigrationsRan);
        Assert.Equal(Scenario.OldImage, s.Docker.App().ImageId);
        Assert.Equal(Scenario.OldImage, s.ChannelTagTarget);
        Assert.True(s.Data.Current!.SameAs(s.Original()));
        // What the failed version wrote is kept next to it until the next successful update.
        Assert.Contains("20261212000000_UpdateE2eMarker", s.Data.Failed[Failed].Migrations);
        Assert.Contains($"restore {Backup} 20261201140500", s.Data.Calls);
    }

    [Fact]
    public async Task Interrupted_after_start_with_healthy_new_version_completes_the_update()
    {
        var s = Interrupted(RollbackPhases.Started, newRunning: true);
        s.Data.Failed["klarix.db.failed-20261101120000"] = s.Original();   // left by an earlier failed update
        var status = await Recover(s);
        Assert.Equal(RunStates.Succeeded, status.State);
        Assert.Null(status.Error);
        Assert.Equal(Scenario.NewImage, s.Docker.App().ImageId);
        Assert.Equal("done", status.Steps.Single(x => x.Id == "cleanup").State);
        Assert.Empty(s.Data.Failed);
        Assert.Contains("prune_failed", s.Data.Calls);
    }

    [Fact]
    public async Task Failing_recovery_ends_rollback_failed_with_manual_steps()
    {
        var s = Interrupted(RollbackPhases.Started, newRunning: false);
        // The backup no longer matches its checksum (damaged on disk): it is never restored.
        s.Data.FailOn["restore"] = () => new DatabaseException("checksum_mismatch", "The copy does not match its .sha256.");
        var status = await Recover(s);
        Assert.Equal(RunStates.RollbackFailed, status.State);
        Assert.Equal(Codes.RollbackFailed, status.Error!.Code);
        Assert.Equal(["database:checksum_mismatch"], status.Error.Params);
        // The manual steps name the idempotent restore through the updater image, with the run's stamp.
        Assert.Contains($"db restore {Backup} 20261201140500", status.Error.Detail);
        Assert.Contains("--mount '" + Scenario.DataMount + "'", status.Error.Detail);
        Assert.Contains("--user " + Scenario.HelperUser, status.Error.Detail);
        Assert.Contains(Failed, status.Error.Detail);
    }

    // ---------- an updater stopped in the middle of the restore (rollback_database) ----------

    // Each step of the restore can be the last one done before the kill; the recovery finishes the restore and the
    // result is the same as an uninterrupted one: klarix.db is the backup, the failed version's state is kept once.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task A_restore_stopped_after_any_of_its_steps_is_finished_by_the_recovery(int step)
    {
        var s = new Scenario();
        s.Probe.Unhealthy.Add(Scenario.NewImage);
        s.NewVersionMigrates();
        s.Data.WalBytes = 4096;
        var stop = new CancellationTokenSource();
        s.Docker.OnComposeUp = c =>
        {
            if (c.ImageId != Scenario.NewImage) return;
            var db = s.Data.Current!;
            db.Migrations.Add("20261212000000_UpdateE2eMarker");
            db.Rows["Transactions"] += 5;
            s.Data.InterruptRestore = (step, () => { stop.Cancel(); return new OperationCanceledException(stop.Token); });
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new UpdateRun(s.Services()).ExecuteAsync(s.Request(RunId), stop.Token));
        Assert.True(s.Fs.FileExists("/state/lock"));
        Assert.Equal(step >= 2, s.Data.Current is null);

        var status = await Recover(s);

        Assert.Equal(RunStates.Interrupted, status.State);
        Assert.Equal(true, status.DatabaseRestored);
        Assert.True(s.Data.Current!.SameAs(s.Original()));
        Assert.Equal(0, s.Data.WalBytes);
        Assert.False(s.Data.RollbackTemp);
        Assert.Equal([Failed], s.Data.Failed.Keys.ToList());
        Assert.Contains("20261212000000_UpdateE2eMarker", s.Data.Failed[Failed].Migrations);
        Assert.Equal(Scenario.OldImage, s.Docker.App().ImageId);
    }

    // The restore had finished and the old version ran again (and wrote) when the updater was stopped during the health
    // check of the way back: the recovery's way back must not restore a second time over what the old version wrote.
    [Fact]
    public async Task A_finished_restore_is_not_repeated_over_what_the_old_version_wrote_since()
    {
        var s = new Scenario();
        s.Probe.Unhealthy.Add(Scenario.NewImage);
        s.NewVersionMigrates();
        var stop = new CancellationTokenSource();
        s.Docker.OnComposeUp = c =>
        {
            if (c.ImageId == Scenario.NewImage) { s.Data.Current!.Migrations.Add("20261212000000_UpdateE2eMarker"); return; }
            s.Data.Current!.Rows["Transactions"] += 3;     // the old version runs again and a user adds three bookings
            stop.Cancel();
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new UpdateRun(s.Services()).ExecuteAsync(s.Request(RunId), stop.Token));
        var written = s.Data.Current!.Clone();
        s.Docker.OnComposeUp = null;

        var status = await Recover(s);

        Assert.Equal(RunStates.Interrupted, status.State);
        Assert.True(s.Data.Current!.SameAs(written));
        Assert.Equal(40, s.Data.Current.Rows["Transactions"]);
        Assert.Contains("bereits zurückgesichert", s.RunLog(RunId));
    }

    // ---------- leftovers in the backup folder (killed during backup or backup_verify) ----------

    private const string HiddenChecksumTemp = "/backups/." + Backup + ".sha256.0a1b2c3d4e5f.tmp";

    // A run killed in phase "stopped" whose record already names the backup (it is written before the copy starts).
    private static Scenario InterruptedWithBackupRecord()
    {
        var s = Interrupted(RollbackPhases.Stopped);
        var record = RollbackStore.Read(s.Fs, s.Options, RunId, out _)!;
        RollbackStore.Write(s.Fs, s.Options, record with { BackupFile = Backup });
        return s;
    }

    [Fact]
    public async Task A_copy_killed_while_it_was_written_is_removed()
    {
        var s = InterruptedWithBackupRecord();
        s.Fs.Put("/backups/" + Backup + ".tmp", "SQLite format 3 partial");

        var status = await Recover(s);

        Assert.Equal(RunStates.Interrupted, status.State);
        Assert.False(s.Fs.FileExists("/backups/" + Backup + ".tmp"));
        Assert.False(s.Fs.FileExists("/backups/" + Backup));
        Assert.Contains(Backup + ".tmp", s.RunLog(RunId));
        Assert.True(s.Docker.App().Running);
        Assert.True(s.Data.Current!.SameAs(s.Original()));
    }

    [Fact]
    public async Task A_copy_without_checksum_that_is_intact_gets_its_checksum_and_the_hidden_temp_file_goes()
    {
        // Killed between "move to the final name" and "checksum written": the checks had all passed before the move.
        var s = InterruptedWithBackupRecord();
        s.Fs.Put("/backups/" + Backup, "SQLite format 3 (invented)");
        s.Data.KnowCopy("/backups/" + Backup, s.Original());
        s.Fs.Put(HiddenChecksumTemp, "partial");

        await Recover(s);

        Assert.False(s.Fs.FileExists(HiddenChecksumTemp));
        Assert.True(s.Fs.FileExists("/backups/" + Backup));
        Assert.StartsWith(s.Fs.Sha256Hex("/backups/" + Backup) + "  " + Backup, s.Fs.Text("/backups/" + Backup + ".sha256"));
        Assert.Contains("nachgetragen", s.RunLog(RunId));
        Assert.Contains("seal " + Backup, s.Data.Calls);
    }

    [Fact]
    public async Task A_copy_without_checksum_that_does_not_read_is_marked_unverified_and_never_gets_a_checksum()
    {
        var s = InterruptedWithBackupRecord();
        s.Fs.Put("/backups/" + Backup, "cut off");   // the fake helper does not know this file: not a readable database

        await Recover(s);

        Assert.False(s.Fs.FileExists("/backups/" + Backup));
        Assert.True(s.Fs.FileExists("/backups/" + Backup + ".unverified"));
        Assert.False(s.Fs.FileExists("/backups/" + Backup + ".sha256"));
        Assert.Contains("gilt nicht als geprüft", s.RunLog(RunId));
    }

    [Fact]
    public async Task A_verified_backup_and_foreign_files_are_never_touched()
    {
        var s = InterruptedWithBackupRecord();
        s.Data.PutVerifiedBackup(Backup, s.Original());
        var checksum = s.Fs.Text("/backups/" + Backup + ".sha256");
        // Files that look similar but are not this run's: another backup, the operator's own files, another run's temp files.
        const string other = "klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-130000.db";
        s.Fs.Put("/backups/" + other + ".tmp", "another run");
        s.Fs.Put("/backups/." + other + ".sha256.0a1b2c3d4e5f.tmp", "another run");
        s.Fs.Put("/backups/my-own-backup.db", "SQLite format 3");
        s.Fs.Put("/backups/.hidden-own-file.tmp", "x");

        await Recover(s);

        Assert.Equal(checksum, s.Fs.Text("/backups/" + Backup + ".sha256"));
        Assert.True(s.Fs.FileExists("/backups/" + Backup));
        Assert.True(s.Fs.FileExists("/backups/" + other + ".tmp"));
        Assert.True(s.Fs.FileExists("/backups/." + other + ".sha256.0a1b2c3d4e5f.tmp"));
        Assert.True(s.Fs.FileExists("/backups/my-own-backup.db"));
        Assert.True(s.Fs.FileExists("/backups/.hidden-own-file.tmp"));
        Assert.DoesNotContain(s.Data.Calls, c => c.StartsWith("seal", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_run_without_a_backup_name_leaves_the_backup_folder_alone()
    {
        var s = Interrupted(RollbackPhases.Stopping);
        s.Fs.Put("/backups/" + Backup + ".tmp", "not named by this run");

        await Recover(s);

        Assert.True(s.Fs.FileExists("/backups/" + Backup + ".tmp"));
    }

    // An updater stopped during "backup" (the helper copies) or "backup_verify" (the helper checks): the app is started
    // again, klarix.db was never changed, the half-done copy is cleaned up.
    [Theory]
    [InlineData("backup")]
    [InlineData("verify")]
    public async Task An_updater_stopped_during_the_backup_steps_brings_back_the_old_version_with_unchanged_data(string verb)
    {
        var s = new Scenario();
        var stop = new CancellationTokenSource();
        s.Data.FailOn[verb] = () =>
        {
            // "backup": the helper had begun writing the copy; "verify": the copy is complete and being checked.
            if (verb == "backup") s.Fs.Put("/backups/" + Backup + ".tmp", "SQLite format 3 partial");
            stop.Cancel();
            return new OperationCanceledException(stop.Token);
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new UpdateRun(s.Services()).ExecuteAsync(s.Request(RunId), stop.Token));
        Assert.False(s.Docker.App().Running);
        Assert.True(s.Fs.FileExists("/backups/" + Backup + ".tmp"));
        s.Data.FailOn.Clear();

        var status = await Recover(s);

        Assert.Equal(RunStates.Interrupted, status.State);
        Assert.NotEqual(true, status.DatabaseRestored);
        Assert.True(s.Docker.App().Running);
        Assert.True(s.Data.Current!.SameAs(s.Original()));
        Assert.False(s.Fs.FileExists("/backups/" + Backup + ".tmp"));
        Assert.DoesNotContain(s.Data.Calls, c => c.StartsWith("restore", StringComparison.Ordinal));
    }

    // ---------- a run of the PostgreSQL time (protocol 1) ----------

    [Fact]
    public async Task A_rollback_record_of_protocol_1_is_handed_to_the_operator_and_nothing_is_touched()
    {
        var s = Interrupted(null);
        s.Docker.App().Running = false;
        s.Docker.Calls.Clear();
        const string legacy = """
            {"schema":1,"runId":"3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11","phase":"started","project":"klarix","appService":"klarix",
             "projectDirectory":"/project","composeFiles":["/project/compose.yaml"],"imageRepository":"ghcr.io/sushiflux/klarix","channelTag":"nightly",
             "oldImageId":"sha256:1111111111111111111111111111111111111111111111111111111111111111","newImageId":null,
             "oldContainerId":"a0a0a0a0a0a0","database":"klarix","rollbackDatabase":"klarix_rollback",
             "backupFile":"klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-140500.dump","fromVersion":"v2026.12.1.0.1",
             "targetVersion":"v2026.12.12.0.88","targetChannel":"nightly","runningChannel":"nightly","migrationsBefore":null,
             "schemaHashBefore":null,"startedAt":"2026-12-01T14:05:00Z"}
            """;
        s.Fs.Put($"/state/runs/{RunId}/rollback.json", legacy);
        Assert.Null(RollbackStore.Read(s.Fs, s.Options, RunId, out var problem));
        Assert.Equal(RollbackStore.LegacySchema, problem);

        var status = await Recover(s);

        Assert.Equal(RunStates.Interrupted, status.State);
        Assert.Equal(Codes.RecoverySkipped, status.Error!.Code);
        Assert.Equal([Recovery.InstallationChanged], status.Error.Params);
        Assert.Contains("klarix_rollback", status.Error.Detail);
        Assert.Contains("klarix_failed_20261201140500", status.Error.Detail);
        Assert.Contains("klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-140500.dump", status.Error.Detail);
        // Nothing touched: no container started or stopped, no tag, no helper, no file of the data folder.
        Assert.DoesNotContain(s.Docker.Calls, c => c.StartsWith("start", StringComparison.Ordinal) || c.StartsWith("stop", StringComparison.Ordinal)
            || c.StartsWith("tag", StringComparison.Ordinal) || c.StartsWith("compose_up", StringComparison.Ordinal) || c.StartsWith("rm", StringComparison.Ordinal));
        Assert.Empty(s.Data.Calls);
        Assert.False(s.Docker.App().Running);
    }

    [Fact]
    public async Task Lock_with_garbage_is_removed()
    {
        var s = new Scenario();
        s.Fs.Put("/state/lock", "../../etc/passwd\n");
        await new Recovery(s.Services()).RunAsync();
        Assert.False(s.Fs.FileExists("/state/lock"));
        Assert.Empty(s.Docker.Calls);
    }

    [Fact]
    public async Task Without_lock_recovery_does_nothing()
    {
        var s = new Scenario();
        await new Recovery(s.Services()).RunAsync();
        Assert.Empty(s.Docker.Calls);
        Assert.Empty(s.Data.Calls);
    }

    [Theory]
    [InlineData("oldImageId", "sha256:1111111111111111111111111111111111111111111111111111111111111111", "sha256:abc; rm -rf /")]
    [InlineData("dataMount", Scenario.DataMount, "type=bind,src=/,dst=/data")]
    [InlineData("dataMount", Scenario.DataMount, "type=volume,src=klarix_data,dst=/data,readonly")]
    [InlineData("backupsMount", Scenario.BackupsMount, "type=bind,src=/srv/klarix/backups,dst=/data")]
    [InlineData("helperUser", Scenario.HelperUser, "0:0")]
    [InlineData("helperImage", Scenario.SelfImage, "ghcr.io/evil/image:latest")]
    public void Tampered_rollback_record_is_not_used(string field, string value, string tampered)
    {
        var s = Interrupted(RollbackPhases.Verified);
        var path = $"/state/runs/{RunId}/rollback.json";
        var text = s.Fs.Text(path)!;
        var key = "\"" + field + "\": \"" + value + "\"";
        Assert.Contains(key, text);
        s.Fs.Put(path, text.Replace(key, "\"" + field + "\": \"" + tampered + "\"", StringComparison.Ordinal));
        Assert.Null(RollbackStore.Read(s.Fs, s.Options, RunId, out var problem));
        Assert.Equal(field, problem);
    }
}

public sealed class RetentionTests
{
    private static string Id(int i) => $"3f0c9a52-6c0e-4a4e-9d55-{i:x12}";

    private static void Record(Scenario s, int i, string state, string? backup, DateTime started)
    {
        var id = Id(i);
        s.Fs.CreateDirectory("/state/runs/" + id);
        var status = new RunStatus(id, Scenario.OldVersion, Scenario.NewVersion, started) { BackupFile = backup };
        if (state != RunStates.Running)
            status.Finish(state, state == RunStates.Succeeded ? null : new UpdateRunError("updater.health_timeout", ["300"], null, null), started.AddMinutes(2));
        s.Fs.Put($"/state/runs/{id}/status.json", Serialize(status.Build(started.AddMinutes(2))));
        s.Fs.Put($"/update/runs/{id}.log", "log");
        if (backup is not null)
        {
            s.Fs.Put("/backups/" + backup, "SQLite format 3");
            s.Fs.Put("/backups/" + backup + ".sha256", "x");
        }
    }

    private static string Copy(int i) => $"klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-14{i:00}00.db";
    private static string LegacyDump(int i) => $"klarix-2026.11.1.0.1-to-2026.11.12.0.88-20261101-14{i:00}00.dump";

    [Fact]
    public void Keeps_the_last_twenty_runs()
    {
        var s = new Scenario();
        for (var i = 0; i < 25; i++) Record(s, i, RunStates.Succeeded, null, new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(i));
        new Retention(s.Services()).PruneRuns(null);
        var kept = s.Fs.ListDirectories("/state/runs").Select(Path.GetFileName).ToHashSet();
        Assert.Equal(20, kept.Count);
        Assert.DoesNotContain(Id(4), kept);
        Assert.Contains(Id(5), kept);
        Assert.Equal(20, s.Fs.ListFiles("/update/runs").Count);
        Assert.False(s.Fs.FileExists($"/update/runs/{Id(0)}.log"));
    }

    [Fact]
    public void Keeps_three_successful_backups_and_drops_failed_ones_after_a_success()
    {
        var s = new Scenario();
        var t = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        Record(s, 1, RunStates.Succeeded, Copy(1), t.AddDays(1));
        Record(s, 2, RunStates.Succeeded, Copy(2), t.AddDays(2));
        Record(s, 3, RunStates.RolledBack, Copy(3), t.AddDays(3));
        Record(s, 4, RunStates.Succeeded, Copy(4), t.AddDays(4));
        Record(s, 5, RunStates.Running, Copy(5), t.AddDays(5));      // the run that just succeeded (cleanup is part of it)
        s.Fs.Put("/backups/my-own-backup.db", "SQLite format 3");
        s.Fs.Put("/backups/" + Copy(8) + ".unverified", "marked by a recovery");
        s.Fs.Put("/backups/" + Copy(9) + ".tmp", "partial");

        new Retention(s.Services()).PruneDumps(Id(5));

        var left = s.Fs.ListFiles("/backups").Select(Path.GetFileName).ToList();
        Assert.Contains(Copy(5), left);
        Assert.Contains(Copy(4), left);
        Assert.Contains(Copy(2), left);
        Assert.Contains(Copy(2) + ".sha256", left);
        Assert.DoesNotContain(Copy(1), left);
        Assert.DoesNotContain(Copy(3), left);
        Assert.DoesNotContain(Copy(8) + ".unverified", left);
        Assert.DoesNotContain(Copy(9) + ".tmp", left);
        Assert.Contains("my-own-backup.db", left);   // never touches what is not ours
    }

    // The PostgreSQL dumps of the time before the move to SQLite carry the same naming scheme with .dump: the retention
    // counts their runs like any other and removes them once three newer successful backups exist.
    [Fact]
    public void Dumps_of_the_postgresql_time_are_pruned_like_the_others()
    {
        var s = new Scenario();
        var t = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        Record(s, 1, RunStates.Succeeded, LegacyDump(1), t.AddDays(1));
        Record(s, 2, RunStates.Succeeded, LegacyDump(2), t.AddDays(2));
        Record(s, 3, RunStates.Succeeded, Copy(3), t.AddDays(3));
        Record(s, 4, RunStates.Running, Copy(4), t.AddDays(4));
        s.Fs.Put("/backups/my-own-backup.dump", "PGDMP");

        new Retention(s.Services()).PruneDumps(Id(4));

        var left = s.Fs.ListFiles("/backups").Select(Path.GetFileName).ToList();
        Assert.Contains(Copy(4), left);
        Assert.Contains(Copy(3), left);
        Assert.Contains(LegacyDump(2), left);
        Assert.DoesNotContain(LegacyDump(1), left);
        Assert.DoesNotContain(LegacyDump(1) + ".sha256", left);
        Assert.Contains("my-own-backup.dump", left);
    }

    [Fact]
    public async Task Backup_of_a_failed_run_stays_until_the_next_success()
    {
        var s = new Scenario();
        s.Probe.Unhealthy.Add(Scenario.NewImage);
        s.NewVersionMigrates();
        var failed = await new UpdateRun(s.Services()).ExecuteAsync(s.Request());
        s.Docker.OnComposeUp = null;
        Assert.Equal(RunStates.RolledBack, failed.State);
        Assert.True(s.Fs.FileExists("/backups/" + failed.BackupFile));
        Assert.NotEmpty(s.Data.Failed);

        s.Probe.Unhealthy.Clear();
        s.Clock.UtcNow = s.Clock.UtcNow.AddMinutes(5);
        var ok = await new UpdateRun(s.Services()).ExecuteAsync(s.Request());
        Assert.Equal(RunStates.Succeeded, ok.State);
        Assert.False(s.Fs.FileExists("/backups/" + failed.BackupFile));
        Assert.True(s.Fs.FileExists("/backups/" + ok.BackupFile));
        // The failed version's klarix.db.failed-<stamp> goes at the next success as well.
        Assert.Empty(s.Data.Failed);
    }
}
