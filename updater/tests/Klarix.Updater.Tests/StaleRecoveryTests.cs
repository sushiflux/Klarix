using Klarix.Api.Versioning;
using Klarix.Updater.Docker;
using Klarix.Updater.Health;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Tests;

// Delta pentest 2026-12-01, M1: the recovery acted on the record of an interrupted run however old it was and whatever
// ran meanwhile. The operator stops the updater during an update, updates by hand ("docker compose pull && docker compose
// up -d", to another version or back to the old one) and switches the updater on again days later: the recovery then
// swapped the database back to the pre-update copy (everything written since went to klarix_failed_*, which the next
// successful update drops) and/or started the old image. Now it recovers only an installation that is still the one the
// run left behind, and otherwise touches nothing. The normal cases (a kill or stop and a restart, a host reboot) recover
// as before. All versions, images and numbers are invented.
public sealed class StaleRecoveryTests
{
    private const string Lock = "/state/lock";
    private const string RollbackCopy = "klarix_rollback";
    private const string RollbackTag = Scenario.Repo + ":klarix-rollback";
    private const string Third = "sha256:7777777777777777777777777777777777777777777777777777777777777777";
    private const string ThirdVersion = "v2026.12.20.0.99";

    private static readonly string[] Mutating = ["stop ", "start ", "tag ", "compose_up ", "rm "];
    private static readonly string[] MutatingDb = ["swap ", "drop ", "create ", "restore "];

    // Runs a request until the stop the test arranged cancels it (as StopDuringRunTests does).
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

    private static Task<UpdateRequest> StopDuringHealth(Scenario s)
    {
        var stop = new CancellationTokenSource();
        s.Clock.OnDelay = () => { if (s.Docker.App().ImageId == Scenario.NewImage) stop.Cancel(); };
        return RunUntilStopped(s, stop);
    }

    private static Task<UpdateRequest> StopDuringBackupVerify(Scenario s)
    {
        var stop = new CancellationTokenSource();
        s.Db.FailOn["rowcounts"] = () => { stop.Cancel(); return new OperationCanceledException(stop.Token); };
        return RunUntilStopped(s, stop);
    }

    // Starts the service again; it runs until its first wait after the recovery released the lock. Returns the index of
    // the first docker and database call of the restart.
    private static async Task<(int Docker, int Db)> Restart(Scenario s)
    {
        var marks = (s.Docker.Calls.Count, s.Db.Calls.Count);
        using var cts = new CancellationTokenSource();
        s.Clock.OnDelay = () => { if (!s.Fs.FileExists(Lock)) cts.Cancel(); };
        await new UpdaterService(s.Services()).RunAsync(cts.Token);
        s.Clock.OnDelay = null;
        Assert.Empty(s.InvalidStatusWrites);
        return marks;
    }

    // The operator's own image of a third version (as "docker compose pull" leaves it).
    private static void PullThirdByHand(Scenario s)
    {
        s.Docker.Images[Third] = Scenario.Image(Third, ThirdVersion, null);
        s.Docker.Tags[Scenario.Repo + ":nightly"] = Third;
        s.Probe.Versions[Third] = new AppVersion(ThirdVersion, "v2026.12.20", "nightly");
    }

    // "docker compose up -d" by hand: Compose recreates the app from the image its channel tag points at.
    private static void ComposeUpByHand(Scenario s) =>
        s.Docker.ComposeUpAsync(new ComposeTarget("klarix", "/srv/klarix", ["/srv/klarix/compose.yaml"], []), "klarix").GetAwaiter().GetResult();

    // Nothing was touched by the restart: no container, image or tag call that changes anything, no database change.
    private static void NothingTouchedSince(Scenario s, (int Docker, int Db) marks)
    {
        var docker = s.Docker.Calls.Skip(marks.Docker).ToList();
        var db = s.Db.Calls.Skip(marks.Db).ToList();
        Assert.DoesNotContain(docker, c => Mutating.Any(m => c.StartsWith(m, StringComparison.Ordinal)));
        Assert.DoesNotContain(db, c => MutatingDb.Any(m => c.StartsWith(m, StringComparison.Ordinal)));
    }

    private static void HandedOff(Scenario s, UpdateRequest request, string reason)
    {
        Assert.False(s.Fs.FileExists(Lock));
        var status = s.PublicStatus()!;
        Assert.Equal(request.Id, status.RunId);
        Assert.Equal(RunStates.Interrupted, status.State);
        Assert.Equal(Codes.RecoverySkipped, status.Error!.Code);
        Assert.Equal(new[] { reason }, status.Error.Params);
        Assert.False(status.AppOffline);
        Assert.NotEqual(true, status.DatabaseRestored);
        var log = s.RunLog(request.Id);
        Assert.Contains("Die Wiederherstellung ändert deshalb nichts", log);
        Assert.Contains("Reste dieses Laufs", log);
        Assert.DoesNotContain("Rücksicherung startet", log);
        Assert.DoesNotContain("Datenbank zurückgetauscht", log);
    }

    // ---------- regressions of the pentest reproduction ----------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_stale_run_after_a_manual_update_to_another_version_leaves_the_installation_and_its_data_alone(bool keepLock)
    {
        var s = new Scenario();
        s.NewVersionMigrates();
        var request = await StopDuringHealth(s);
        if (!keepLock) s.Fs.DeleteFile(Lock);

        // Days later: the operator updated by hand to a third version, and users wrote data with it.
        s.Clock.UtcNow = s.Clock.UtcNow.AddDays(3);
        PullThirdByHand(s);
        s.Docker.App().ImageId = Third;
        s.Docker.App().Running = true;
        s.Db.Dbs["klarix"].Rows["public.Transactions"] += 100;
        var rows = new Dictionary<string, long>(s.Db.Dbs["klarix"].Rows);
        var migrations = s.Db.Dbs["klarix"].Migrations.ToList();

        var marks = await Restart(s);

        HandedOff(s, request, Recovery.InstallationChanged);
        NothingTouchedSince(s, marks);
        Assert.Equal(Third, s.Docker.App().ImageId);
        Assert.True(s.Docker.App().Running);
        Assert.Equal(Third, s.ChannelTagTarget);
        Assert.Equal(rows, s.Db.Dbs["klarix"].Rows);
        Assert.Equal(migrations, s.Db.Dbs["klarix"].Migrations);
        Assert.DoesNotContain(s.Db.Dbs.Keys, k => k.StartsWith("klarix_failed_", StringComparison.Ordinal));
        // The leftovers stay where they are and the log says how to remove them.
        Assert.True(s.Db.Dbs.ContainsKey(RollbackCopy));
        Assert.True(s.Docker.Tags.ContainsKey(RollbackTag));
        var log = s.RunLog(request.Id);
        Assert.Contains(Third, log);
        Assert.Contains("DROP DATABASE \"klarix_rollback\"", log);
        Assert.Contains("docker image rm " + RollbackTag, log);
        Assert.Contains("backups/" + s.PublicStatus()!.BackupFile, log);
    }

    [Fact]
    public async Task A_stale_run_stopped_before_the_new_version_started_leaves_a_manual_update_alone()
    {
        var s = new Scenario();
        var request = await StopDuringBackupVerify(s);
        var dump = RollbackStore.Read(s.Fs, s.Options, request.Id, out _)!.BackupFile!;

        // Two days later the operator ran "docker compose pull && docker compose up -d" to a third version that migrated.
        s.Clock.UtcNow = s.Clock.UtcNow.AddDays(2);
        PullThirdByHand(s);
        ComposeUpByHand(s);
        s.Db.Dbs["klarix"].Migrations.Add("20261220000000_Manual");
        var manualContainer = s.Docker.App().Id;

        var marks = await Restart(s);

        HandedOff(s, request, Recovery.InstallationChanged);
        NothingTouchedSince(s, marks);
        Assert.Equal(manualContainer, s.Docker.App().Id);
        Assert.Equal(Third, s.Docker.App().ImageId);
        Assert.True(s.Docker.App().Running);
        Assert.Equal(Third, s.ChannelTagTarget);
        Assert.Contains("20261220000000_Manual", s.Db.Dbs["klarix"].Migrations);
        // Not even the run's own leftovers in the backup folder and the copy are removed.
        Assert.True(s.Db.Dbs.ContainsKey(RollbackCopy));
        Assert.True(s.Fs.FileExists("/backups/" + dump + ".tmp"));
        Assert.Contains("backups/" + dump + ".tmp", s.RunLog(request.Id));
    }

    [Fact]
    public async Task A_manual_return_to_the_old_image_after_the_run_started_the_new_one_is_left_alone()
    {
        var s = new Scenario();
        s.NewVersionMigrates();
        var request = await StopDuringHealth(s);

        // Twenty minutes later the operator went back to the old version by hand: Compose recreated the app from the old
        // image. Its image is one the run knows, but the run did not create this container.
        s.Clock.UtcNow = s.Clock.UtcNow.AddMinutes(20);
        s.Docker.Tags[Scenario.Repo + ":nightly"] = Scenario.OldImage;
        s.Docker.OnComposeUp = null;
        ComposeUpByHand(s);
        s.Db.Dbs["klarix"].Rows["public.Transactions"] += 20;
        var rows = new Dictionary<string, long>(s.Db.Dbs["klarix"].Rows);
        var manualContainer = s.Docker.App().Id;

        var marks = await Restart(s);

        HandedOff(s, request, Recovery.InstallationChanged);
        NothingTouchedSince(s, marks);
        Assert.Equal(manualContainer, s.Docker.App().Id);
        Assert.Equal(Scenario.OldImage, s.Docker.App().ImageId);
        Assert.Equal(rows, s.Db.Dbs["klarix"].Rows);
        Assert.True(s.Db.Dbs.ContainsKey(RollbackCopy));
        Assert.Contains("von Hand neu erstellt", s.RunLog(request.Id));
    }

    // ---------- the normal cases stay as they were ----------

    [Fact]
    public async Task A_host_reboot_restarts_but_does_not_recreate_the_containers_and_the_run_is_recovered_as_before()
    {
        var s = new Scenario();
        s.NewVersionMigrates();
        var request = await StopDuringHealth(s);
        var newContainer = s.Docker.App().Id;

        // The host reboots ten minutes later: every container is restarted (same container, same creation time), and the
        // new version does not come up healthy. The way back with the database swap is still right here.
        s.Clock.UtcNow = s.Clock.UtcNow.AddMinutes(10);
        foreach (var c in s.Docker.Containers.Values) { c.Running = false; c.Running = true; c.RestartCount++; }
        Assert.Equal(newContainer, s.Docker.App().Id);
        s.Probe.Unhealthy.Add(Scenario.NewImage);

        await Restart(s);

        Assert.False(s.Fs.FileExists(Lock));
        var status = s.PublicStatus()!;
        Assert.Equal(RunStates.Interrupted, status.State);
        Assert.Equal(Codes.Interrupted, status.Error!.Code);
        Assert.Equal(true, status.DatabaseRestored);
        Assert.Contains(s.Db.Calls, c => c.StartsWith("swap", StringComparison.Ordinal));
        Assert.Equal(Scenario.OldImage, s.Docker.App().ImageId);
        Assert.Equal(Scenario.OldImage, s.ChannelTagTarget);
        Assert.Equal(["20261101000000_Initial", "20261120000000_Budgets"], s.Db.Dbs["klarix"].Migrations);
    }

    [Fact]
    public async Task A_healthy_new_version_left_alone_for_days_is_still_completed()
    {
        var s = new Scenario();
        s.NewVersionMigrates();
        var request = await StopDuringHealth(s);

        s.Clock.UtcNow = s.Clock.UtcNow.AddDays(3);
        await Restart(s);

        var status = s.PublicStatus()!;
        Assert.Equal(request.Id, status.RunId);
        Assert.Equal(RunStates.Succeeded, status.State);
        Assert.Equal(Scenario.NewImage, s.Docker.App().ImageId);
        Assert.False(s.Db.Dbs.ContainsKey(RollbackCopy));
        Assert.DoesNotContain(s.Db.Calls, c => c.StartsWith("swap", StringComparison.Ordinal));
    }

    // The gap the container checks leave: nothing was changed by hand, but the updater was off for hours while the app
    // (the new version) kept running and could be used. A swap now would push all of that into klarix_failed_*.
    [Fact]
    public async Task An_unchanged_but_stale_run_whose_new_version_is_not_healthy_is_handed_off_instead_of_swapping_the_database()
    {
        var s = new Scenario();
        s.NewVersionMigrates();
        var request = await StopDuringHealth(s);
        s.Clock.UtcNow = s.Clock.UtcNow.AddHours(3);
        s.Db.Dbs["klarix"].Rows["public.Transactions"] += 12;
        var rows = new Dictionary<string, long>(s.Db.Dbs["klarix"].Rows);
        s.Probe.Unhealthy.Add(Scenario.NewImage);

        var marks = await Restart(s);

        HandedOff(s, request, Recovery.StaleRun);
        NothingTouchedSince(s, marks);
        Assert.Equal(Scenario.NewImage, s.Docker.App().ImageId);
        Assert.Equal(rows, s.Db.Dbs["klarix"].Rows);
        Assert.True(s.Db.Dbs.ContainsKey(RollbackCopy));
    }

    [Fact]
    public async Task Without_Docker_the_installation_cannot_be_checked_and_nothing_is_touched()
    {
        var s = new Scenario();
        s.NewVersionMigrates();
        var request = await StopDuringHealth(s);
        s.Docker.FailOn["ps"] = () => new DockerException("exit_1", "Cannot connect to the Docker daemon");
        var marks = (s.Docker.Calls.Count, s.Db.Calls.Count);

        await new Recovery(s.Services()).RunAsync();

        Assert.False(s.Fs.FileExists(Lock));
        var status = s.PublicStatus()!;
        Assert.Equal(RunStates.RollbackFailed, status.State);
        Assert.Equal(Codes.RollbackFailed, status.Error!.Code);
        Assert.Contains("docker compose up -d", status.Error.Detail);
        NothingTouchedSince(s, marks);
        Assert.True(s.Db.Dbs.ContainsKey(RollbackCopy));
        Assert.Contains("nicht prüfbar", s.RunLog(request.Id));
    }

    // ---------- the rule itself ----------

    [Fact]
    public void A_compose_call_still_running_in_the_record_allows_its_timeout_after_the_step_started()
    {
        var t = new DateTime(2026, 12, 1, 14, 5, 0, DateTimeKind.Utc);
        var status = new RunStatus("3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11", Scenario.OldVersion, Scenario.NewVersion, t);
        status.Begin(StepIds.StartApp, t.AddMinutes(1));
        var record = status.Build(t.AddMinutes(1));
        Assert.Equal(t.AddMinutes(1) + DockerCli.ComposeTimeout, InstallationCheck.LatestOwnCreation(record, t.AddMinutes(1)));

        status.Done(StepIds.StartApp, t.AddMinutes(2));
        status.Begin(StepIds.Health, t.AddMinutes(2));
        record = status.Build(t.AddMinutes(2));
        Assert.Equal(t.AddMinutes(2), InstallationCheck.LatestOwnCreation(record, t.AddMinutes(2)));

        // No record at all: nothing says a Compose call was not running.
        Assert.Equal(t + DockerCli.ComposeTimeout, InstallationCheck.LatestOwnCreation(null, t));
    }

    [Theory]
    [InlineData("2026-12-01T14:05:00.123456789Z", "2026-12-01T14:05:00.1234567Z")]
    [InlineData("2026-12-01T14:05:00Z", "2026-12-01T14:05:00Z")]
    [InlineData("2026-12-01T15:05:00.5+01:00", "2026-12-01T14:05:00.5Z")]
    [InlineData("0001-01-01T00:00:00Z", null)]
    [InlineData("yesterday", null)]
    [InlineData(null, null)]
    public void The_creation_time_of_docker_inspect_is_read_in_UTC(string? value, string? expected)
    {
        var parsed = DockerCli.ParseCreated(value);
        if (expected is null) Assert.Null(parsed);
        else
        {
            Assert.Equal(DateTime.Parse(expected, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal), parsed);
            Assert.Equal(DateTimeKind.Utc, parsed!.Value.Kind);
        }
    }

    [Fact]
    public void Inspect_carries_the_creation_time()
    {
        var container = DockerCli.ParseContainer("""
            [{"Id":"abc123abc123","Name":"/klarix-klarix-1","Created":"2026-11-30T08:15:42.987654321Z",
              "Image":"sha256:1111111111111111111111111111111111111111111111111111111111111111",
              "State":{"Running":true},"Config":{"Image":"ghcr.io/sushiflux/klarix:nightly"}}]
            """);
        Assert.Equal(new DateTime(2026, 11, 30, 8, 15, 42, DateTimeKind.Utc).AddTicks(9876543), container.Created);
    }
}

// Delta pentest 2026-12-01, D1: every refused request with a fresh id gets a record, and the retention kept the newest 20
// records of any kind; the dumps it keeps are those of the succeeded runs among them. Twenty refusals (forty seconds of
// requests from anyone who can write to /update) pushed the succeeded runs out, and the next successful update deleted
// their dumps. Refused requests are now counted apart and never cost a backup.
public sealed class RefusalFloodRetentionTests
{
    [Fact]
    public async Task Twenty_refusals_never_cost_the_dump_of_an_earlier_successful_update()
    {
        var s = new Scenario();
        var service = new UpdaterService(s.Services());
        var first = s.Request();
        s.WriteRequest(first);
        var r1 = (await service.PollOnceAsync())!;
        Assert.Equal(RunStates.Succeeded, r1.State);
        var dump1 = r1.BackupFile!;

        // Twenty requests that are refused (expired), each with a fresh id.
        for (var i = 0; i < 20; i++)
        {
            s.Clock.UtcNow = s.Clock.UtcNow.AddSeconds(2);
            s.WriteRequest(s.Request(at: s.Clock.UtcNow.AddMinutes(-30)));
            Assert.Null(await service.PollOnceAsync());
        }
        Assert.True(s.Fs.DirectoryExists("/state/runs/" + first.Id));

        // The next real update: v2026.12.12.0.88 -> v2026.12.13.0.89.
        s.Clock.UtcNow = s.Clock.UtcNow.AddMinutes(5);
        const string Img3 = "sha256:8888888888888888888888888888888888888888888888888888888888888888";
        s.Docker.Registry[Scenario.Repo + ":2026.12.13.0.89"] = Scenario.Image(Img3, "v2026.12.13.0.89", "sha256:9999999999999999999999999999999999999999999999999999999999999999");
        s.Probe.Versions[Img3] = new AppVersion("v2026.12.13.0.89", "v2026.12.13", "nightly");
        s.Source_.Add("v2026.12.13.0.89-nightly");
        s.WriteRequest(s.Request(from: Scenario.NewVersion, target: "v2026.12.13.0.89"));
        var r2 = (await service.PollOnceAsync())!;

        Assert.Equal(RunStates.Succeeded, r2.State);
        Assert.True(s.Fs.DirectoryExists("/state/runs/" + first.Id));
        Assert.True(s.Fs.FileExists("/backups/" + dump1));
        Assert.True(s.Fs.FileExists("/backups/" + dump1 + ".sha256"));
        Assert.True(s.Fs.FileExists("/backups/" + r2.BackupFile));
    }

    private static string Id(int i) => $"3f0c9a52-6c0e-4a4e-9d55-{i:x12}";

    private static void Record(Scenario s, int i, string state, string? dump, DateTime started)
    {
        var id = Id(i);
        s.Fs.CreateDirectory("/state/runs/" + id);
        var status = new RunStatus(id, Scenario.OldVersion, Scenario.NewVersion, started) { BackupFile = dump };
        status.Finish(state, state == RunStates.Succeeded ? null : new UpdateRunError("updater.request_expired", null, null, null), started.AddMinutes(1));
        s.Fs.Put($"/state/runs/{id}/status.json", Serialize(status.Build(started.AddMinutes(1))));
        s.Fs.Put($"/update/runs/{id}.log", "log");
    }

    [Fact]
    public void Refused_records_are_kept_apart_and_never_push_out_other_runs()
    {
        var s = new Scenario();
        var t = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        Record(s, 1, RunStates.Succeeded, "klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261101-000000.dump", t);
        Record(s, 2, RunStates.RolledBack, null, t.AddDays(1));
        for (var i = 0; i < 25; i++) Record(s, 100 + i, RunStates.Refused, null, t.AddDays(2).AddSeconds(2 * i));

        new Retention(s.Services()).PruneRuns(null);

        var kept = s.Fs.ListDirectories("/state/runs").Select(Path.GetFileName).ToHashSet();
        Assert.Contains(Id(1), kept);
        Assert.Contains(Id(2), kept);
        // The newest 20 refusals stay, the 5 oldest go (with their log copies).
        Assert.Equal(22, kept.Count);
        for (var i = 0; i < 5; i++) Assert.DoesNotContain(Id(100 + i), kept);
        Assert.Contains(Id(105), kept);
        Assert.False(s.Fs.FileExists($"/update/runs/{Id(100)}.log"));
        Assert.True(s.Fs.FileExists($"/update/runs/{Id(1)}.log"));
    }
}

// The cleanup's line about the old image said "bleibt" although the image was gone: removing the rollback tag already
// deleted it (its last tag, no container), so the removal by ID failed and was read as "still in use".
public sealed class CleanupImageLogTests
{
    [Fact]
    public async Task An_old_image_whose_last_tag_was_the_rollback_tag_is_logged_as_removed()
    {
        var s = new Scenario();
        s.Docker.Tags.Remove(Scenario.Repo + ":2026.12.1.0.1");   // only the channel tag named the old image

        var request = s.Request();
        var status = await new UpdateRun(s.Services()).ExecuteAsync(request);

        Assert.Equal(RunStates.Succeeded, status.State);
        Assert.False(s.Docker.Images.ContainsKey(Scenario.OldImage));
        var log = s.RunLog(request.Id);
        Assert.Contains($"Altes Image {Scenario.OldImage} entfernt.", log);
        Assert.DoesNotContain($"Altes Image {Scenario.OldImage} bleibt", log);
    }

    [Fact]
    public async Task An_old_image_with_another_tag_is_logged_as_kept()
    {
        var s = new Scenario();   // the old image also carries its version tag
        var request = s.Request();
        var status = await new UpdateRun(s.Services()).ExecuteAsync(request);

        Assert.Equal(RunStates.Succeeded, status.State);
        Assert.True(s.Docker.Images.ContainsKey(Scenario.OldImage));
        Assert.Contains($"Altes Image {Scenario.OldImage} bleibt (noch benutzt oder weiter getaggt).", s.RunLog(request.Id));
    }
}
