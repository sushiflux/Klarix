using Klarix.Api.Versioning;
using Klarix.Updater.Docker;
using Klarix.Updater.Infrastructure;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Tests;

// The self-update: it must say why it does not start (a socket mount that Compose would plan differently), only claim
// "started" for a helper that really started, and the helper's own words must reach the log (the container is not --rm).
public sealed class SelfUpdateTests
{
    private const string RunId = "3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11";
    private const string DesktopSocket = "/run/host-services/docker.proxy.sock";

    private static void NewUpdaterImageAvailable(Scenario s) =>
        s.Docker.Registry[Scenario.Repo + "-updater:2026.12.12.0.88"] =
            new(Scenario.NewUpdaterImage, [], [Scenario.Repo + "-updater@" + Scenario.NewDigest],
                new Dictionary<string, string> { ["org.opencontainers.image.version"] = "2026.12.12.0.88", ["org.opencontainers.image.source"] = Scenario.Source });

    // Docker Desktop: the host side of the socket mount is reported as its proxy socket, the Compose file (default
    // DOCKER_SOCKET) plans /var/run/docker.sock.
    private static void DockerDesktop(Scenario s) =>
        s.Docker.Containers[Scenario.SelfId].Mounts[1] = new MountInfo("bind", DesktopSocket, "/var/run/docker.sock", null);

    private static Task<ComposeContext> Resolve(Scenario s) =>
        ComposeResolver.ResolveAsync(s.Docker, s.Fs, s.Options, Scenario.Hostname, default);

    // ---------- the reason is named before anything starts ----------

    [Fact]
    public async Task A_socket_mount_that_Compose_plans_differently_skips_the_self_update_and_names_what_to_set()
    {
        var s = new Scenario();
        NewUpdaterImageAvailable(s);
        DockerDesktop(s);
        var compose = await Resolve(s);

        var helper = await new SelfUpdate(s.Services()).PrepareAsync(compose, Scenario.NewVersion, RunId, default);

        Assert.Null(helper);
        var log = s.Stdout.ToString();
        Assert.Contains("übersprungen", log);
        Assert.Contains(DesktopSocket, log);                          // what is mounted now
        Assert.Contains("/var/run/docker.sock", log);                 // what Compose would mount
        Assert.Contains("DOCKER_SOCKET=" + DesktopSocket, log);       // what to set
        Assert.Contains("Docker Desktop", log);
        Assert.Contains(SelfUpdate.ManualHint, log);
        // Nothing was pulled, tagged or started for a self-update that cannot work.
        Assert.DoesNotContain(s.Docker.Calls, c => c.StartsWith("pull", StringComparison.Ordinal) || c.StartsWith("tag", StringComparison.Ordinal) || c.StartsWith("run", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_skipped_self_update_never_says_started_and_starts_no_helper()
    {
        var s = new Scenario();
        NewUpdaterImageAvailable(s);
        DockerDesktop(s);
        var compose = await Resolve(s);

        await new SelfUpdate(s.Services()).TryStartAsync(compose, Scenario.NewVersion, BuildChannel.Nightly, RunId, default);

        Assert.Empty(s.Docker.Helpers);
        Assert.DoesNotContain("gestartet", s.Stdout.ToString());
        Assert.Contains("DOCKER_SOCKET", s.Stdout.ToString());
    }

    [Fact]
    public async Task A_compose_file_without_the_socket_mount_is_named_too()
    {
        var s = new Scenario();
        NewUpdaterImageAvailable(s);
        s.Docker.ComposeConfigByService["updater"] = new ComposeServiceConfig([]);
        var compose = await Resolve(s);

        Assert.Null(await new SelfUpdate(s.Services()).PrepareAsync(compose, Scenario.NewVersion, RunId, default));
        Assert.Contains("ohne den Docker-Socket", s.Stdout.ToString());
    }

    [Fact]
    public async Task A_matching_socket_mount_starts_the_helper_and_only_then_says_so()
    {
        var s = new Scenario();
        NewUpdaterImageAvailable(s);
        // Docker Desktop with DOCKER_SOCKET set as the handbook says: Compose plans the proxy socket too.
        DockerDesktop(s);
        s.Docker.ComposeConfigByService["updater"] = new ComposeServiceConfig([new ComposeMount("bind", DesktopSocket, "/var/run/docker.sock")]);
        var compose = await Resolve(s);

        await new SelfUpdate(s.Services()).TryStartAsync(compose, Scenario.NewVersion, BuildChannel.Nightly, RunId, default);

        var helper = Assert.Single(s.Docker.Helpers);
        Assert.Contains("type=bind,src=" + DesktopSocket + ",dst=/var/run/docker.sock", helper.Mounts);
        Assert.Contains("gestartet", s.Stdout.ToString());
        Assert.DoesNotContain("übersprungen", s.Stdout.ToString());
    }

    [Fact]
    public async Task A_helper_that_cannot_be_started_is_not_reported_as_started()
    {
        var s = new Scenario();
        NewUpdaterImageAvailable(s);
        s.Docker.FailOn["run"] = () => new DockerException("exit_125", "docker: Error response from daemon: conflict");
        var compose = await Resolve(s);

        await new SelfUpdate(s.Services()).TryStartAsync(compose, Scenario.NewVersion, BuildChannel.Nightly, RunId, default);

        Assert.DoesNotContain("gestartet", s.Stdout.ToString());
        Assert.Contains("nicht möglich", s.Stdout.ToString());
    }

    [Fact]
    public async Task The_update_itself_stays_successful_when_the_self_update_is_skipped()
    {
        var s = new Scenario();
        NewUpdaterImageAvailable(s);
        DockerDesktop(s);

        var status = await new UpdateRun(s.Services()).ExecuteAsync(s.Request());

        Assert.Equal(RunStates.Succeeded, status.State);
        Assert.Equal(Scenario.NewImage, s.Docker.App().ImageId);
        Assert.DoesNotContain(s.Docker.Helpers, h => h.Command[0] == "self-replace");   // the reboot probe is a helper too
        Assert.Contains("DOCKER_SOCKET=" + DesktopSocket, s.Stdout.ToString());
        Assert.Empty(s.InvalidStatusWrites);
    }

    [Fact]
    public async Task The_helper_container_is_not_removed_automatically()
    {
        var s = new Scenario();
        NewUpdaterImageAvailable(s);
        var compose = await Resolve(s);

        var helper = await new SelfUpdate(s.Services()).PrepareAsync(compose, Scenario.NewVersion, RunId, default);

        Assert.NotNull(helper);
        Assert.False(helper!.AutoRemove);
        Assert.DoesNotContain("--rm", DockerCli.RunArgs(helper));
        Assert.DoesNotContain(DockerCli.RunArgs(helper), a => a.Contains(Scenario.Password, StringComparison.Ordinal));
    }

    // ---------- the helper's result reaches the log ----------

    private static void Stopped(Scenario s, int exit, string output, string name = "klarix-updater-replace-3f0c9a52", string id = "ab12cd34ef56",
        string label = SelfUpdate.HelperLabel + "=self-replace") =>
        s.Docker.StoppedHelpers.Add(new FakeDocker.StoppedHelper(id, name, exit, output, label));

    [Fact]
    public async Task A_failed_helper_is_logged_with_its_exit_code_and_its_words_and_then_removed()
    {
        var s = new Scenario();
        Stopped(s, 1, RunLog.Prefix + "Der Updater würde mit einem anderen Einhängepunkt /var/run/docker.sock neu erstellt; die Selbstaktualisierung wird abgebrochen.\n");

        await new HelperReaper(s.Services()).RunAsync();

        var log = s.Stdout.ToString();
        Assert.Contains("fehlgeschlagen", log);
        Assert.Contains("Exit-Code 1", log);
        Assert.Contains("anderen Einhängepunkt /var/run/docker.sock", log);
        Assert.Contains(SelfUpdate.ManualHint, log);
        Assert.Empty(s.Docker.StoppedHelpers);
        // The prefix of the helper's own line is not doubled.
        Assert.DoesNotContain(RunLog.Prefix + "  " + RunLog.Prefix, log);
    }

    [Fact]
    public async Task A_helper_that_finished_well_is_logged_as_done_and_removed()
    {
        var s = new Scenario();
        Stopped(s, 0, RunLog.Prefix + "Der Updater wurde durch die neue Version ersetzt.\n");

        await new HelperReaper(s.Services()).RunAsync();

        Assert.Contains("fertig", s.Stdout.ToString());
        Assert.Contains("durch die neue Version ersetzt", s.Stdout.ToString());
        Assert.DoesNotContain("WARNUNG", s.Stdout.ToString());
        Assert.Empty(s.Docker.StoppedHelpers);
    }

    [Fact]
    public async Task A_helper_is_removed_only_after_its_output_was_read()
    {
        var s = new Scenario();
        Stopped(s, 1, "x\n");
        s.Docker.FailOn["logs"] = () => new DockerException("exit_1", "daemon busy");

        await new HelperReaper(s.Services()).RunAsync();

        Assert.Single(s.Docker.StoppedHelpers);
        Assert.DoesNotContain(s.Docker.Calls, c => c.StartsWith("rm_container", StringComparison.Ordinal));
        Assert.Contains("konnte nicht gelesen werden", s.Stdout.ToString());
    }

    [Fact]
    public async Task Only_stopped_helpers_of_this_project_with_the_label_and_the_name_are_touched()
    {
        var s = new Scenario();
        Stopped(s, 1, "mine\n");
        Stopped(s, 1, "another project\n", name: "othershop-updater-replace-3f0c9a52", id: "bb12cd34ef56");
        Stopped(s, 1, "operator container\n", name: "my-backup-job", id: "cc12cd34ef56");
        Stopped(s, 1, "no label\n", name: "klarix-updater-replace-aaaaaaaa", id: "dd12cd34ef56", label: "other=label");
        Stopped(s, 1, "bad name\n", name: "klarix-updater-replace-3f0c9a5z", id: "ee12cd34ef56");

        await new HelperReaper(s.Services()).RunAsync();

        Assert.Equal(["bb12cd34ef56", "cc12cd34ef56", "dd12cd34ef56", "ee12cd34ef56"], s.Docker.StoppedHelpers.Select(h => h.Id).Order().ToList());
        Assert.DoesNotContain("another project", s.Stdout.ToString());
    }

    [Fact]
    public async Task Without_a_stopped_helper_nothing_is_logged()
    {
        var s = new Scenario();

        await new HelperReaper(s.Services()).RunAsync();

        Assert.Empty(s.Stdout.ToString());
    }

    [Fact]
    public async Task The_service_reads_the_result_of_the_last_helper_at_start()
    {
        var s = new Scenario();
        Stopped(s, 1, RunLog.Prefix + "Selbstaktualisierung fehlgeschlagen (exit_1): boom\n");
        using var cts = new CancellationTokenSource();
        s.Clock.OnDelay = () => cts.Cancel();

        await new UpdaterService(s.Services()).RunAsync(cts.Token);

        Assert.Contains("boom", s.Stdout.ToString());
        Assert.Empty(s.Docker.StoppedHelpers);
    }

    // ---------- the docker CLI side ----------

    [Fact]
    public void Stopped_helpers_are_read_from_the_ps_listing()
    {
        var list = DockerCli.ParseFinishedHelpers(
            "ab12cd34ef56\tklarix-updater-replace-3f0c9a52\tExited (1) 3 minutes ago\n" +
            "cd12cd34ef56\tklarix-updater-replace-aaaaaaaa\tExited (0) About an hour ago\n" +
            "ef12cd34ef56\tsomething\tUp 2 minutes\n" +
            "garbage\n");
        Assert.Equal([new FinishedHelper("ab12cd34ef56", "klarix-updater-replace-3f0c9a52", 1),
                      new FinishedHelper("cd12cd34ef56", "klarix-updater-replace-aaaaaaaa", 0)], list);
    }

    [Fact]
    public async Task Listing_logs_and_removal_are_plain_argument_lists()
    {
        var runner = new FakeProcessRunner
        {
            Answer = spec => spec.Arguments.Contains("ps")
                ? new ProcessResult(0, "ab12cd34ef56\tklarix-updater-replace-3f0c9a52\tExited (1) 3 minutes ago\n", "", false)
                : spec.Arguments.Contains("logs") ? new ProcessResult(0, "out\n", "err\n", false) : new ProcessResult(0, "", "", false),
        };
        var docker = new DockerCli(runner, new Dictionary<string, string>());

        var found = Assert.Single(await docker.FindFinishedHelpersAsync("com.klarix.updater.helper=self-replace"));
        Assert.Equal("out\nerr\n", await docker.LogsAsync(found.Id, 40));
        await docker.RemoveContainerAsync(found.Id);
        await Assert.ThrowsAsync<DockerException>(() => docker.RemoveContainerAsync("--force"));

        Assert.Equal(["ps", "--all", "--no-trunc", "--filter", "label=com.klarix.updater.helper=self-replace", "--filter", "status=exited",
            "--format", "{{.ID}}\t{{.Names}}\t{{.Status}}"], runner.Started[0].Arguments);
        Assert.Equal(["logs", "--tail", "40", "--", "ab12cd34ef56"], runner.Started[1].Arguments);
        Assert.Equal(["rm", "--", "ab12cd34ef56"], runner.Started[2].Arguments);
        Assert.Equal(3, runner.Started.Count);
    }
}
