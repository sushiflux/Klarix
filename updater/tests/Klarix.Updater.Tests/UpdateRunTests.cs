using Klarix.Api.Versioning;
using Klarix.Updater.Database;
using Klarix.Updater.Docker;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Tests;

// The state machine of one run with fakes: every step failure ends in the state the contract names, klarix.db
// is always restored once the new container started, and every status file written on the way is one the app
// accepts.
public sealed class UpdateRunTests
{
    private static async Task<(Scenario S, RunStatus Status, UpdateRequest Request)> Run(Action<Scenario>? arrange = null)
    {
        var s = new Scenario();
        arrange?.Invoke(s);
        var request = s.Request();
        var status = await new UpdateRun(s.Services()).ExecuteAsync(request);
        Assert.Empty(s.InvalidStatusWrites);
        Assert.False(s.Fs.FileExists("/state/lock"));
        return (s, status, request);
    }

    private static void NothingChanged(Scenario s)
    {
        Assert.DoesNotContain(s.Docker.Calls, c => c.StartsWith("stop", StringComparison.Ordinal));
        Assert.DoesNotContain(s.Docker.Calls, c => c.StartsWith("compose_up", StringComparison.Ordinal));
        Assert.DoesNotContain(s.Docker.Calls, c => c.StartsWith("tag", StringComparison.Ordinal));
        Assert.Equal(Scenario.OldImage, s.ChannelTagTarget);
        Assert.True(s.Docker.App().Running);
        Assert.DoesNotContain(s.Data.Calls, c => c.StartsWith("backup", StringComparison.Ordinal) || c.StartsWith("restore", StringComparison.Ordinal));
        Assert.True(s.Data.Current is null || s.Data.Current.SameAs(s.Original()));
    }

    [Fact]
    public async Task Success_runs_every_step_and_keeps_a_verified_backup()
    {
        var (s, status, request) = await Run(x => x.NewVersionMigrates());

        Assert.Equal(RunStates.Succeeded, status.State);
        var file = s.PublicStatus()!;
        Assert.Equal(RunStates.Succeeded, file.State);
        Assert.Equal(100, file.Progress);
        Assert.Null(file.Error);
        Assert.False(file.AppOffline);
        Assert.Equal(Scenario.NewDigest, file.TargetDigest);
        Assert.Equal(Scenario.NewImage, file.ImageId);
        Assert.All(file.Steps, step => Assert.Equal("done", step.State));
        Assert.Equal(StepIds.Forward.Select(f => f.Id), file.Steps.Select(x => x.Id));

        // Pinned: the channel tag points at the verified image ID and the container runs exactly it.
        Assert.Equal(Scenario.NewImage, s.ChannelTagTarget);
        Assert.Equal(Scenario.NewImage, s.Docker.App().ImageId);
        Assert.Contains(s.Docker.Calls, c => c == "pull " + Scenario.Repo + ":2026.12.12.0.88");
        Assert.False(s.Docker.Tags.ContainsKey(Scenario.Repo + ":klarix-rollback"));

        // The copy is verified, renamed, has a checksum; nothing was restored.
        var backup = file.BackupFile!;
        Assert.Matches(@"\Aklarix-2026\.12\.1\.0\.1-to-2026\.12\.12\.0\.88-20261201-\d{6}\.db\z", backup);
        Assert.True(s.Fs.FileExists("/backups/" + backup));
        Assert.StartsWith(s.Fs.Sha256Hex("/backups/" + backup) + "  " + backup, s.Fs.Text("/backups/" + backup + ".sha256"));
        Assert.False(s.Fs.FileExists("/backups/" + backup + ".tmp"));
        Assert.Equal(["inspect", "fingerprint", "backup " + backup, "verify " + backup, "prune_failed"], s.Data.Calls);
        Assert.DoesNotContain(s.Data.Calls, c => c.StartsWith("restore", StringComparison.Ordinal));
        // Every helper call reaches the same folders as the same user, through the updater's own image.
        Assert.All(s.Data.Targets, target => Assert.Equal(
            new Klarix.Updater.Database.DataStoreTarget("klarix", Scenario.SelfImage, Scenario.HelperUser, Scenario.DataMount, Scenario.BackupsMount), target));
        // The record of the run carries the same, so the recovery reaches the same folders.
        var record = RollbackStore.Read(s.Fs, s.Options, request.Id, out _)!;
        Assert.Equal(2, record.Schema);
        Assert.Equal((Scenario.DataMount, Scenario.BackupsMount, Scenario.HelperUser, Scenario.SelfImage),
            (record.DataMount, record.BackupsMount, record.HelperUser, record.HelperImage));

        // Order: the app is stopped before the copy (the fake refuses to copy while the app holds its lock) and started
        // after the verification.
        var order = s.Docker.Calls.Select(c => c.Split(' ')[0]).ToList();
        Assert.True(order.IndexOf("pull") < order.IndexOf("stop"));
        Assert.True(order.IndexOf("stop") < order.LastIndexOf("compose_up"));
        Assert.Equal(["running", "succeeded"], s.StatusStates.Distinct());

        // Logs: German operator lines in the master log and the copy for the app.
        Assert.Contains("Update erfolgreich", s.RunLog(request.Id));
        Assert.Equal(s.RunLog(request.Id), s.Fs.Text($"/update/runs/{request.Id}.log"));
        Assert.True(s.Fs.FileExists($"/state/runs/{request.Id}/request.json"));
    }

    [Fact]
    public async Task App_is_reported_offline_while_stopped()
    {
        var s = new Scenario();
        var offlineWhileStopped = new List<bool>();
        s.Docker.FailOn["stop"] = () =>
        {
            offlineWhileStopped.Add(s.PublicStatus()!.AppOffline);
            return null;
        };
        await new UpdateRun(s.Services()).ExecuteAsync(s.Request());
        Assert.Equal([true], offlineWhileStopped);
    }

    [Fact]
    public async Task Docker_unreachable_refuses_without_change()
    {
        var (s, status, _) = await Run(x => x.Docker.Reachable = false);
        Assert.Equal(RunStates.Refused, status.State);
        Assert.Equal(Codes.DockerUnreachable, s.PublicStatus()!.Error!.Code);
        Assert.Equal("failed", s.PublicStatus()!.Steps[0].State);
        Assert.All(s.PublicStatus()!.Steps.Skip(1), step => Assert.Equal("skipped", step.State));
    }

    [Theory]
    [InlineData("pinned")]
    [InlineData("from")]
    [InlineData("mounts")]
    [InlineData("disk")]
    [InlineData("disk_data")]
    [InlineData("unmeasurable_backups")]
    [InlineData("unmeasurable_data")]
    [InlineData("no_database_file")]
    [InlineData("helper_failed")]
    [InlineData("puid0")]
    [InlineData("reboot")]
    [InlineData("project")]
    public async Task Preflight_refusals_change_nothing(string what)
    {
        var expected = what switch
        {
            "pinned" => Codes.ImagePinned, "from" => Codes.FromMismatch, "mounts" => Codes.MountsDiffer,
            "disk" or "disk_data" => Codes.DiskSpace, "unmeasurable_backups" or "unmeasurable_data" => Codes.DiskUnmeasurable,
            "no_database_file" or "helper_failed" or "puid0" => Codes.DbUnreachable, "reboot" => Codes.RebootPending,
            _ => Codes.ProjectMismatch,
        };
        var (s, status, _) = await Run(x =>
        {
            switch (what)
            {
                case "pinned":
                    var app = x.Docker.App();
                    x.Docker.Containers[app.Id] = new FakeDocker.Container
                    {
                        Id = app.Id, Project = app.Project, Service = app.Service, ConfigImage = Scenario.Repo + ":2026.12.1.0.1",
                        ImageId = app.ImageId, Labels = app.Labels, Mounts = app.Mounts, Env = app.Env,
                    };
                    break;
                case "from": x.Probe.Versions[Scenario.OldImage] = new("v2026.12.2.0.7", "v2026.12.2", "nightly");
                    x.Docker.Images[Scenario.OldImage] = Scenario.Image(Scenario.OldImage, "v2026.12.2.0.7", null);
                    break;
                case "mounts":
                    // A relative bind mount ("./data:/data") resolves to /project/data inside the updater.
                    x.Docker.App().Mounts[0] = new MountInfo("bind", "/srv/klarix/data", "/data", null);
                    x.Docker.ComposeConfig = new ComposeServiceConfig([new ComposeMount("bind", "/project/data", "/data"),
                        new ComposeMount("volume", "klarix_update", "/update")]);
                    break;
                // klarix.db is 50 MB (no -wal): /backups needs 100 MB, the data folder 50 + 10 MB + 50 MB for the app's own backup on that volume.
                case "disk": x.Data.BackupsFree = 60L * 1024 * 1024; break;
                case "disk_data": x.Data.DataFree = 30L * 1024 * 1024; break;
                case "unmeasurable_backups": x.Data.BackupsFree = null; x.Data.BackupsFreeError = "IOException: statvfs failed"; break;
                case "unmeasurable_data": x.Data.DataFree = null; x.Data.DataFreeError = "IOException: statvfs failed"; break;
                case "no_database_file": x.Data.Current = null; break;
                case "helper_failed": x.Data.FailOn["inspect"] = () => new DatabaseException("helper_exit_125", "docker: Error response from daemon: invalid mount config"); break;
                case "puid0": x.Docker.App().Env["PUID"] = "0"; break;
                case "reboot": x.Docker.ProbeExit = 10; break;
                case "project": x.Docker.App().Labels["com.docker.compose.project.working_dir"] = "/srv/other"; break;
            }
        });

        Assert.Equal(RunStates.Refused, status.State);
        Assert.Equal(expected, s.PublicStatus()!.Error!.Code);
        NothingChanged(s);
        if (what == "mounts") Assert.Equal(["/data"], s.PublicStatus()!.Error!.Params);
        if (what == "disk") Assert.Equal(["100", "60", "backups"], s.PublicStatus()!.Error!.Params);
        if (what == "disk_data") Assert.Equal(["110", "30", "data_volume"], s.PublicStatus()!.Error!.Params);
        if (what == "unmeasurable_backups") Assert.Equal(["backups"], s.PublicStatus()!.Error!.Params);
        if (what == "unmeasurable_data") Assert.Equal(["data_volume"], s.PublicStatus()!.Error!.Params);
        if (what.StartsWith("unmeasurable", StringComparison.Ordinal)) Assert.Contains("statvfs failed", s.PublicStatus()!.Error!.Detail);
        if (what == "no_database_file") Assert.Equal(["data_file_missing"], s.PublicStatus()!.Error!.Params);
        if (what == "helper_failed") Assert.Equal(["helper_exit_125"], s.PublicStatus()!.Error!.Params);
        if (what == "puid0") Assert.Equal(["app_user_invalid"], s.PublicStatus()!.Error!.Params);
        if (what == "from") Assert.Equal([Scenario.OldVersion, "v2026.12.2.0.7"], s.PublicStatus()!.Error!.Params);
    }

    [Fact]
    public async Task The_wal_counts_towards_the_space_both_folders_need()
    {
        var (s, status, _) = await Run(x =>
        {
            x.Data.WalBytes = 30L * 1024 * 1024;               // 50 MB klarix.db + 30 MB -wal = 80 MB
            x.Data.BackupsFree = 150L * 1024 * 1024;           // needs 160 MB
        });
        Assert.Equal(RunStates.Refused, status.State);
        Assert.Equal(["160", "150", "backups"], s.PublicStatus()!.Error!.Params);
    }

    // The app's own verified copy before migrations goes into its backup root (default <data>/backups, same volume) and is still
    // there when a rollback copies the backup into the data folder: the data volume needs a second database size then.
    // klarix.db is 50 MB: 50 + 10 MB without that copy, 110 MB with it.
    [Theory]
    [InlineData(null, true)]                     // BACKUP_PATH unset: <data>/backups
    [InlineData("/data/custom", true)]           // below the data mount
    [InlineData("/mnt/other", false)]            // not on any mount of the app: not the data volume
    public async Task The_apps_own_backup_on_the_data_volume_counts_towards_its_space(string? backupPath, bool sameVolume)
    {
        var (s, status, _) = await Run(x =>
        {
            x.Data.DataFree = 70L * 1024 * 1024;
            if (backupPath is not null) x.Docker.App().Env["BACKUP_PATH"] = backupPath;
        });
        if (sameVolume)
        {
            Assert.Equal(RunStates.Refused, status.State);
            Assert.Equal(Codes.DiskSpace, s.PublicStatus()!.Error!.Code);
            Assert.Equal(["110", "70", "data_volume"], s.PublicStatus()!.Error!.Params);
        }
        else Assert.NotEqual(RunStates.Refused, status.State);
    }

    [Fact]
    public async Task Newer_release_in_the_list_refuses_target_outdated()
    {
        var (s, status, _) = await Run(x => x.Source_.Add("v2026.12.13.0.89-nightly"));
        Assert.Equal(RunStates.Refused, status.State);
        Assert.Equal(Codes.TargetOutdated, s.PublicStatus()!.Error!.Code);
        Assert.Equal([Scenario.NewVersion, "v2026.12.13.0.89"], s.PublicStatus()!.Error!.Params);
        NothingChanged(s);
        Assert.DoesNotContain(s.Docker.Calls, c => c.StartsWith("pull", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pull_failure_ends_failed_and_the_app_kept_running()
    {
        var (s, status, _) = await Run(x => x.Docker.Registry.Clear());
        Assert.Equal(RunStates.Failed, status.State);
        Assert.Equal(Codes.PullFailed, s.PublicStatus()!.Error!.Code);
        Assert.Equal([Scenario.Repo + ":2026.12.12.0.88", "exit_1"], s.PublicStatus()!.Error!.Params);
        NothingChanged(s);
    }

    [Theory]
    [InlineData("version", "label_version")]
    [InlineData("source", "label_source")]
    [InlineData("digest", "no_digest")]
    public async Task Image_label_checks_fail_before_any_downtime(string what, string reason)
    {
        var (s, status, _) = await Run(x => x.Docker.Registry[Scenario.Repo + ":2026.12.12.0.88"] = what switch
        {
            "version" => Scenario.Image(Scenario.NewImage, "v2026.12.12.0.87", Scenario.NewDigest),
            "source" => Scenario.Image(Scenario.NewImage, Scenario.NewVersion, Scenario.NewDigest, "https://github.com/someone/Klarix"),
            _ => Scenario.Image(Scenario.NewImage, Scenario.NewVersion, null),
        });
        Assert.Equal(RunStates.Failed, status.State);
        Assert.Equal(Codes.ImageUnverified, s.PublicStatus()!.Error!.Code);
        Assert.Equal([reason], s.PublicStatus()!.Error!.Params);
        NothingChanged(s);
    }

    [Fact]
    public async Task Stop_failure_ends_failed_with_the_app_running()
    {
        var (s, status, _) = await Run(x => x.Docker.FailOn["stop"] = () => new DockerException("timeout", "stop timed out"));
        Assert.Equal(RunStates.Failed, status.State);
        Assert.Equal(Codes.BackupFailed, s.PublicStatus()!.Error!.Code);
        Assert.True(s.Docker.App().Running);
        Assert.Equal(Scenario.OldImage, s.ChannelTagTarget);
    }

    [Fact]
    public async Task Backup_failure_restarts_the_old_container_and_leaves_the_database_alone()
    {
        var (s, status, _) = await Run(x => x.Data.FailOn["backup"] = () => new DatabaseException("disk_full", "SQLite: database or disk is full"));
        Assert.Equal(RunStates.Failed, status.State);
        var file = s.PublicStatus()!;
        Assert.Equal(Codes.BackupFailed, file.Error!.Code);
        Assert.Equal(["disk_full"], file.Error.Params);
        Assert.Equal(false, file.DatabaseRestored);
        Assert.False(file.AppOffline);
        Assert.Equal(Scenario.AppId, s.Docker.App().Id);       // the same container, started again
        Assert.True(s.Docker.App().Running);
        Assert.Contains("start " + Scenario.AppId, s.Docker.Calls);
        Assert.DoesNotContain(s.Data.Calls, c => c.StartsWith("restore", StringComparison.Ordinal));
        Assert.True(s.Data.Current!.SameAs(s.Original()));
    }

    // The helper takes the app's lock file: should the app still run (a stop that did not take), nothing is read or copied.
    [Fact]
    public async Task Backup_is_refused_while_the_app_still_holds_its_lock()
    {
        var (s, status, _) = await Run(x => x.Data.AppRunning = () => true);
        Assert.Equal(RunStates.Failed, status.State);
        Assert.Equal(Codes.BackupFailed, s.PublicStatus()!.Error!.Code);
        Assert.Equal(["app_running"], s.PublicStatus()!.Error!.Params);
        Assert.DoesNotContain(s.Data.Calls, c => c.StartsWith("backup", StringComparison.Ordinal));
        Assert.True(s.Docker.App().Running);
    }

    [Fact]
    public async Task The_record_names_the_backup_before_it_is_written_and_forgets_it_when_the_copy_fails()
    {
        var s = new Scenario();
        var request = s.Request();
        string? namedWhileDumping = null;
        s.Data.FailOn["backup"] = () =>
        {
            // An updater killed right now leaves a half-written ".tmp" file; the recovery finds it by the name in this record.
            namedWhileDumping = RollbackStore.Read(s.Fs, s.Options, request.Id, out _)?.BackupFile;
            return new DatabaseException("disk_full", "SQLite: database or disk is full");
        };

        var status = await new UpdateRun(s.Services()).ExecuteAsync(request);

        Assert.Equal(RunStates.Failed, status.State);
        Assert.Matches(@"\Aklarix-2026\.12\.1\.0\.1-to-2026\.12\.12\.0\.88-20261201-\d{6}\.db\z", namedWhileDumping);
        Assert.Null(RollbackStore.Read(s.Fs, s.Options, request.Id, out _)?.BackupFile);   // a failed copy is not a backup
    }

    [Fact]
    public async Task Verification_failure_restarts_the_old_version_and_never_names_the_copy_a_backup()
    {
        var (s, status, _) = await Run(x => x.Data.AfterBackup = copy => copy.Rows["Transactions"] -= 1);
        Assert.Equal(RunStates.Failed, status.State);
        Assert.Equal(Codes.BackupVerifyFailed, s.PublicStatus()!.Error!.Code);
        Assert.Equal(["row_counts"], s.PublicStatus()!.Error!.Params);
        Assert.Contains("Transactions", s.PublicStatus()!.Error!.Detail);
        Assert.DoesNotContain(s.Fs.AllFiles, f => f.EndsWith(".db", StringComparison.Ordinal) || f.EndsWith(".sha256", StringComparison.Ordinal));
        Assert.True(s.Docker.App().Running);
        Assert.Equal(Scenario.OldImage, s.Docker.App().ImageId);
        Assert.Null(s.PublicStatus()!.BackupFile);
    }

    [Fact]
    public async Task Start_failure_rolls_back_image_and_database()
    {
        var (s, status, _) = await Run(x =>
        {
            var first = true;
            x.Docker.FailOn["compose_up"] = () =>
            {
                if (!first) return null;
                first = false;
                return new DockerException("exit_1", "Error response from daemon: port is already allocated");
            };
        });
        Assert.Equal(RunStates.RolledBack, status.State);
        var file = s.PublicStatus()!;
        Assert.Equal(Codes.StartFailed, file.Error!.Code);
        Assert.Equal(true, file.DatabaseRestored);
        Assert.Equal(Scenario.OldImage, s.ChannelTagTarget);
        Assert.Equal(Scenario.OldImage, s.Docker.App().ImageId);
        Assert.Contains(s.Data.Calls, c => c.StartsWith("restore klarix-", StringComparison.Ordinal) && c.EndsWith(" 20261201140500", StringComparison.Ordinal));
        Assert.Equal(["rollback_image", "rollback_database", "rollback_health"], file.Steps.Skip(9).Select(x => x.Id));
        Assert.All(file.Steps.Skip(9), x => Assert.Equal("done", x.State));
    }

    [Fact]
    public async Task Health_timeout_after_migrations_restores_old_data_exactly()
    {
        var (s, status, request) = await Run(x =>
        {
            x.NewVersionMigrates();
            x.Probe.Unhealthy.Add(Scenario.NewImage);
        });

        Assert.Equal(RunStates.RolledBack, status.State);
        var file = s.PublicStatus()!;
        Assert.Equal(Codes.HealthTimeout, file.Error!.Code);
        Assert.Equal(["300"], file.Error.Params);
        Assert.Equal(true, file.MigrationsRan);
        Assert.Equal(true, file.DatabaseRestored);
        // The error names the copy of the log the app reads (/update/runs/<runId>.log), and the copy holds the whole run.
        Assert.Equal(request.Id + ".log", file.Error.LogFile);
        Assert.Equal(s.RunLog(request.Id), s.Fs.Text($"/update/runs/{request.Id}.log"));
        Assert.Contains("beendet: rolled_back", s.Fs.Text($"/update/runs/{request.Id}.log"));

        // The data is the state from before the update: the marker table and its migration row are gone.
        var db = s.Data.Current!;
        Assert.Equal(["20261101000000_Initial", "20261120000000_Budgets"], db.Migrations);
        Assert.False(db.Rows.ContainsKey("E2eMarker"));
        Assert.Equal(37, db.Rows["Transactions"]);
        Assert.True(db.SameAs(s.Original()));
        // The failed version's klarix.db is kept for diagnosis under the run's archive name, in the data folder.
        var archive = Assert.Single(s.Data.Failed.Keys);
        Assert.Equal("klarix.db.failed-20261201140500", archive);
        Assert.Contains("20261212000000_UpdateE2eMarker", s.Data.Failed[archive].Migrations);
        Assert.Contains("liegt im Datenordner als klarix.db.failed-20261201140500", s.RunLog(request.Id));

        Assert.Equal(Scenario.OldImage, s.ChannelTagTarget);
        Assert.Equal(Scenario.OldImage, s.Docker.App().ImageId);
        Assert.False(file.AppOffline);
        Assert.Contains("Die neue Version hat Migrationen ausgeführt", s.RunLog(request.Id));
    }

    [Fact]
    public async Task Database_is_restored_even_without_migrations()
    {
        var (s, status, _) = await Run(x =>
        {
            // The new version only changes data at start (no migration), then fails.
            x.Docker.OnComposeUp = c => { if (c.ImageId == Scenario.NewImage) x.Data.Current!.Rows["Accounts"] = 1; };
            x.Probe.Unhealthy.Add(Scenario.NewImage);
        });
        Assert.Equal(RunStates.RolledBack, status.State);
        Assert.Equal(false, s.PublicStatus()!.MigrationsRan);
        Assert.Equal(true, s.PublicStatus()!.DatabaseRestored);
        Assert.Equal(4, s.Data.Current!.Rows["Accounts"]);
    }

    [Fact]
    public async Task Wrong_version_answer_rolls_back_with_version_mismatch()
    {
        var (s, status, _) = await Run(x => x.Probe.Versions[Scenario.NewImage] = new("v2026.12.11.0.80", "v2026.12.11", "nightly"));
        Assert.Equal(RunStates.RolledBack, status.State);
        Assert.Equal(Codes.VersionMismatch, s.PublicStatus()!.Error!.Code);
        Assert.Equal([Scenario.NewVersion, "v2026.12.11.0.80"], s.PublicStatus()!.Error!.Params);
    }

    [Fact]
    public async Task Restart_loop_of_the_new_container_rolls_back_quickly()
    {
        var s = new Scenario();
        s.Probe.Unhealthy.Add(Scenario.NewImage);
        var delays = 0;
        s.Clock.OnDelay = () =>
        {
            if (++delays == 3 && s.Docker.App().ImageId == Scenario.NewImage) s.Docker.App().RestartCount = 1;
        };
        var status = await new UpdateRun(s.Services()).ExecuteAsync(s.Request());
        Assert.Equal(RunStates.RolledBack, status.State);
        Assert.Equal(Codes.StartFailed, s.PublicStatus()!.Error!.Code);
        Assert.Equal(["restarting"], s.PublicStatus()!.Error!.Params);
    }

    [Fact]
    public async Task Rollback_failure_ends_rollback_failed_with_manual_steps()
    {
        var (s, status, request) = await Run(x =>
        {
            x.Probe.Unhealthy.Add(Scenario.NewImage);
            x.Data.FailOn["restore"] = () => new DatabaseException("checksum_mismatch", "The copy does not match its .sha256.");
        });
        Assert.Equal(RunStates.RollbackFailed, status.State);
        var error = s.PublicStatus()!.Error!;
        Assert.Equal(Codes.RollbackFailed, error.Code);
        Assert.Equal(["database:checksum_mismatch"], error.Params);
        Assert.Contains("updater.health_timeout", error.Detail);
        // The manual restore: the same helper, its image, user and folders, the run's backup and stamp; repeatable.
        Assert.Contains("docker run --rm --network none --read-only --tmpfs /tmp --cap-drop ALL --security-opt no-new-privileges:true " +
            "--user 1000:1000 --mount '" + Scenario.DataMount + "' --mount '" + Scenario.BackupsMount + "' --entrypoint /app/klarix-updater " +
            Scenario.SelfImage + " db restore klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-140500.db 20261201140500", error.Detail);
        Assert.Contains("klarix.db.failed-20261201140500", error.Detail);
        Assert.Contains("docker tag " + Scenario.OldImage + " " + Scenario.Repo + ":nightly", error.Detail);
        Assert.Contains("Manuelle Wiederherstellung", s.RunLog(request.Id));
        Assert.Equal("failed", s.PublicStatus()!.Steps.Single(x => x.Id == "rollback_database").State);
    }

    [Fact]
    public async Task Busy_lock_refuses_the_request()
    {
        var s = new Scenario();
        s.Fs.Put("/state/lock", "3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11\n");
        var status = await new UpdateRun(s.Services()).ExecuteAsync(s.Request());
        Assert.Equal(RunStates.Refused, status.State);
        Assert.True(s.Fs.FileExists("/state/lock"));      // the other run's lock is left alone
        Assert.Empty(s.InvalidStatusWrites);
        Assert.Equal(Codes.Busy, s.PublicStatus()!.Error!.Code);
        Assert.Empty(s.Docker.Calls);
    }

    [Fact]
    public async Task Secrets_never_reach_log_or_status()
    {
        var (s, status, request) = await Run(x => x.Docker.FailOn["pull"] = () =>
            new DockerException("exit_1", "denied: token " + Scenario.Password + " rejected"));
        Assert.Equal(RunStates.Failed, status.State);
        Assert.DoesNotContain(Scenario.Password, s.RunLog(request.Id));
        Assert.DoesNotContain(Scenario.Password, s.Fs.Text("/update/status.json"));
        Assert.DoesNotContain(Scenario.Password, s.Stdout.ToString());
        Assert.Contains("***", s.PublicStatus()!.Error!.Detail);
        Assert.All(s.Fs.AllFiles, f => Assert.DoesNotContain(Scenario.Password, s.Fs.Text(f) ?? ""));
    }

    [Fact]
    public async Task Self_update_helper_starts_after_success_when_the_updater_is_older()
    {
        var (s, status, request) = await Run(x =>
        {
            x.Docker.Registry["ghcr.io/sushiflux/klarix-updater:2026.12.12.0.88"] =
                new(Scenario.NewUpdaterImage, [], ["ghcr.io/sushiflux/klarix-updater@" + Scenario.NewDigest],
                    new Dictionary<string, string> { ["org.opencontainers.image.version"] = "2026.12.12.0.88", ["org.opencontainers.image.source"] = Scenario.Source });
        });
        Assert.Equal(RunStates.Succeeded, status.State);
        Assert.True(s.Docker.Helpers.Any(h => h.Command[0] == "self-replace"), s.Stdout.ToString());
        var helper = Assert.Single(s.Docker.Helpers, h => h.Command[0] == "self-replace");
        Assert.Equal(Scenario.NewUpdaterImage, helper.Image);
        Assert.Equal(Scenario.NewUpdaterImage, s.Docker.Tags["ghcr.io/sushiflux/klarix-updater:nightly"]);
        Assert.Equal("klarix-updater-replace-" + request.Id[..8], helper.Name);
    }
}
