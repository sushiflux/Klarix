using System.Text;
using Klarix.Api.Versioning;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Tests;

// Plan D5.11: a lock found at start means the updater died mid-run; the state from before the update comes
// back (or a healthy new version is kept), and the run ends "interrupted".
public sealed class RecoveryTests
{
    private const string RunId = "3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11";

    // A run that got as far as `phase`: lock, request copy, running status, rollback record, and the
    // matching state of containers, tags and databases.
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
        if (phase is RollbackPhases.Verified or RollbackPhases.Starting or RollbackPhases.Started)
            s.Db.Dbs["klarix_rollback"] = s.Db.Dbs["klarix"].Clone();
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
        var state = new RollbackState(1, RunId, phase, "klarix", "klarix", "/project", ["/project/compose.yaml"], Scenario.Repo, "nightly",
            Scenario.OldImage, Scenario.NewImage, Scenario.AppId, "klarix", "klarix_rollback",
            phase is RollbackPhases.Stopping or RollbackPhases.Stopped ? null : "klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-140500.dump",
            Scenario.OldVersion, Scenario.NewVersion, "nightly", "nightly",
            ["20261101000000_Initial", "20261120000000_Budgets"], "hash-schema-v1000000000", s.Clock.UtcNow);
        RollbackStore.Write(s.Fs, s.Options, state);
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
        Assert.Contains("Wiederherstellung", s.RunLog(RunId));
    }

    [Fact]
    public async Task Interrupted_backup_starts_the_old_container_and_drops_the_copy()
    {
        var s = Interrupted(RollbackPhases.Verified);
        var status = await Recover(s);
        Assert.Equal(RunStates.Interrupted, status.State);
        Assert.Equal(false, status.DatabaseRestored);
        Assert.True(s.Docker.App().Running);
        Assert.Equal(Scenario.AppId, s.Docker.App().Id);
        Assert.False(s.Db.Dbs.ContainsKey("klarix_rollback"));
        Assert.DoesNotContain(s.Db.Calls, c => c.StartsWith("swap", StringComparison.Ordinal));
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
        Assert.Equal(["20261101000000_Initial", "20261120000000_Budgets"], s.Db.Dbs["klarix"].Migrations);
    }

    [Fact]
    public async Task Interrupted_after_start_with_healthy_new_version_completes_the_update()
    {
        var s = Interrupted(RollbackPhases.Started, newRunning: true);
        var status = await Recover(s);
        Assert.Equal(RunStates.Succeeded, status.State);
        Assert.Null(status.Error);
        Assert.Equal(Scenario.NewImage, s.Docker.App().ImageId);
        Assert.False(s.Db.Dbs.ContainsKey("klarix_rollback"));
        Assert.Equal("done", status.Steps.Single(x => x.Id == "cleanup").State);
    }

    [Fact]
    public async Task Failing_recovery_ends_rollback_failed_with_manual_steps()
    {
        var s = Interrupted(RollbackPhases.Started, newRunning: false);
        s.Db.Dbs.Remove("klarix_rollback");    // the verified copy is gone: the swap cannot work
        var status = await Recover(s);
        Assert.Equal(RunStates.RollbackFailed, status.State);
        Assert.Equal(Codes.RollbackFailed, status.Error!.Code);
        Assert.Contains("pg_restore", status.Error.Detail);
        Assert.Contains("klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-140500.dump", status.Error.Detail);
    }

    // ---------- leftovers in the backup folder (killed during backup or backup_verify) ----------

    private const string Dump = "klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-140500.dump";
    private const string HiddenChecksumTemp = "/backups/." + Dump + ".sha256.0a1b2c3d4e5f.tmp";

    // A run killed in phase "stopped" whose record already names the dump (it is written before the dump starts).
    private static Scenario InterruptedWithBackupRecord()
    {
        var s = Interrupted(RollbackPhases.Stopped);
        var record = RollbackStore.Read(s.Fs, s.Options, RunId, out _)!;
        RollbackStore.Write(s.Fs, s.Options, record with { BackupFile = Dump });
        return s;
    }

    // The dump as a finished verification leaves it (moved to its final name), readable for the fake pg_restore.
    private static async Task PutFinalDump(Scenario s)
    {
        await s.Db.DumpAsync("klarix", "/backups/" + Dump);
        s.Db.Calls.Clear();
    }

    [Fact]
    public async Task A_dump_killed_while_it_was_written_is_removed()
    {
        var s = InterruptedWithBackupRecord();
        s.Fs.Put("/backups/" + Dump + ".tmp", "PGDMP partial");

        var status = await Recover(s);

        Assert.Equal(RunStates.Interrupted, status.State);
        Assert.False(s.Fs.FileExists("/backups/" + Dump + ".tmp"));
        Assert.False(s.Fs.FileExists("/backups/" + Dump));
        Assert.Contains(Dump + ".tmp", s.RunLog(RunId));
    }

    [Fact]
    public async Task A_dump_without_checksum_whose_contents_read_gets_its_checksum_and_the_hidden_temp_file_goes()
    {
        // Killed between "move to the final name" and "checksum written": the checks had all passed before the move.
        var s = InterruptedWithBackupRecord();
        await PutFinalDump(s);
        s.Fs.Put(HiddenChecksumTemp, "partial");

        await Recover(s);

        Assert.False(s.Fs.FileExists(HiddenChecksumTemp));
        Assert.True(s.Fs.FileExists("/backups/" + Dump));
        Assert.StartsWith(s.Fs.Sha256Hex("/backups/" + Dump) + "  " + Dump, s.Fs.Text("/backups/" + Dump + ".sha256"));
        Assert.Contains("nachgetragen", s.RunLog(RunId));
    }

    [Fact]
    public async Task A_dump_without_checksum_that_does_not_read_is_marked_unverified_and_never_gets_a_checksum()
    {
        var s = InterruptedWithBackupRecord();
        s.Fs.Put("/backups/" + Dump, "PGDMP cut off");   // the fake pg_restore does not know this file: not a readable archive

        await Recover(s);

        Assert.False(s.Fs.FileExists("/backups/" + Dump));
        Assert.True(s.Fs.FileExists("/backups/" + Dump + ".unverified"));
        Assert.False(s.Fs.FileExists("/backups/" + Dump + ".sha256"));
        Assert.Contains("gilt nicht als geprüft", s.RunLog(RunId));
    }

    [Fact]
    public async Task A_verified_dump_and_foreign_files_are_never_touched()
    {
        var s = InterruptedWithBackupRecord();
        await PutFinalDump(s);
        s.Fs.Put("/backups/" + Dump + ".sha256", "kept  " + Dump + "\n");
        // Files that look similar but are not this run's: another dump, the operator's own files, another run's temp files.
        const string other = "klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-130000.dump";
        s.Fs.Put("/backups/" + other + ".tmp", "another run");
        s.Fs.Put("/backups/." + other + ".sha256.0a1b2c3d4e5f.tmp", "another run");
        s.Fs.Put("/backups/my-own-backup.dump", "PGDMP");
        s.Fs.Put("/backups/.hidden-own-file.tmp", "x");

        await Recover(s);

        Assert.Equal("kept  " + Dump + "\n", s.Fs.Text("/backups/" + Dump + ".sha256"));
        Assert.True(s.Fs.FileExists("/backups/" + Dump));
        Assert.True(s.Fs.FileExists("/backups/" + other + ".tmp"));
        Assert.True(s.Fs.FileExists("/backups/." + other + ".sha256.0a1b2c3d4e5f.tmp"));
        Assert.True(s.Fs.FileExists("/backups/my-own-backup.dump"));
        Assert.True(s.Fs.FileExists("/backups/.hidden-own-file.tmp"));
    }

    [Fact]
    public async Task A_run_without_a_backup_name_leaves_the_backup_folder_alone()
    {
        var s = Interrupted(RollbackPhases.Stopping);
        s.Fs.Put("/backups/" + Dump + ".tmp", "not named by this run");

        await Recover(s);

        Assert.True(s.Fs.FileExists("/backups/" + Dump + ".tmp"));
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
        Assert.Empty(s.Db.Calls);
    }

    [Fact]
    public void Tampered_rollback_record_is_not_used()
    {
        var s = Interrupted(RollbackPhases.Verified);
        var path = $"/state/runs/{RunId}/rollback.json";
        s.Fs.Put(path, s.Fs.Text(path)!.Replace(Scenario.OldImage, "sha256:abc; rm -rf /", StringComparison.Ordinal));
        Assert.Null(RollbackStore.Read(s.Fs, s.Options, RunId, out var problem));
        Assert.Equal("oldImageId", problem);
    }
}

public sealed class RetentionTests
{
    private static string Id(int i) => $"3f0c9a52-6c0e-4a4e-9d55-{i:x12}";

    private static void Record(Scenario s, int i, string state, string? dump, DateTime started)
    {
        var id = Id(i);
        s.Fs.CreateDirectory("/state/runs/" + id);
        var status = new RunStatus(id, Scenario.OldVersion, Scenario.NewVersion, started) { BackupFile = dump };
        if (state != RunStates.Running)
            status.Finish(state, state == RunStates.Succeeded ? null : new UpdateRunError("updater.health_timeout", ["300"], null, null), started.AddMinutes(2));
        s.Fs.Put($"/state/runs/{id}/status.json", Serialize(status.Build(started.AddMinutes(2))));
        s.Fs.Put($"/update/runs/{id}.log", "log");
        if (dump is not null)
        {
            s.Fs.Put("/backups/" + dump, "PGDMP");
            s.Fs.Put("/backups/" + dump + ".sha256", "x");
        }
    }

    private static string Dump(int i) => $"klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-14{i:00}00.dump";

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
    public void Keeps_three_successful_dumps_and_drops_failed_ones_after_a_success()
    {
        var s = new Scenario();
        var t = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        Record(s, 1, RunStates.Succeeded, Dump(1), t.AddDays(1));
        Record(s, 2, RunStates.Succeeded, Dump(2), t.AddDays(2));
        Record(s, 3, RunStates.RolledBack, Dump(3), t.AddDays(3));
        Record(s, 4, RunStates.Succeeded, Dump(4), t.AddDays(4));
        Record(s, 5, RunStates.Running, Dump(5), t.AddDays(5));      // the run that just succeeded (cleanup is part of it)
        s.Fs.Put("/backups/my-own-backup.dump", "PGDMP");
        s.Fs.Put("/backups/" + Dump(8) + ".unverified", "PGDMP marked by a recovery");
        s.Fs.Put("/backups/" + Dump(9) + ".tmp", "partial");

        new Retention(s.Services()).PruneDumps(Id(5));

        var left = s.Fs.ListFiles("/backups").Select(Path.GetFileName).ToList();
        Assert.Contains(Dump(5), left);
        Assert.Contains(Dump(4), left);
        Assert.Contains(Dump(2), left);
        Assert.Contains(Dump(2) + ".sha256", left);
        Assert.DoesNotContain(Dump(1), left);
        Assert.DoesNotContain(Dump(3), left);
        Assert.DoesNotContain(Dump(9) + ".tmp", left);
        Assert.Contains("my-own-backup.dump", left);   // never touches what is not ours
    }

    [Fact]
    public async Task Dump_of_a_failed_run_stays_until_the_next_success()
    {
        var s = new Scenario();
        s.Probe.Unhealthy.Add(Scenario.NewImage);
        var failed = await new UpdateRun(s.Services()).ExecuteAsync(s.Request());
        Assert.Equal(RunStates.RolledBack, failed.State);
        Assert.True(s.Fs.FileExists("/backups/" + failed.BackupFile));

        s.Probe.Unhealthy.Clear();
        s.Clock.UtcNow = s.Clock.UtcNow.AddMinutes(5);
        var ok = await new UpdateRun(s.Services()).ExecuteAsync(s.Request());
        Assert.Equal(RunStates.Succeeded, ok.State);
        Assert.False(s.Fs.FileExists("/backups/" + failed.BackupFile));
        Assert.True(s.Fs.FileExists("/backups/" + ok.BackupFile));
        // The failed version's database is dropped at the next success as well.
        Assert.DoesNotContain(s.Db.Dbs.Keys, k => k.StartsWith("klarix_failed_", StringComparison.Ordinal));
    }
}
