using Klarix.Api.Versioning;
using Klarix.Updater.Docker;
using Klarix.Updater.Health;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Tests;

// Pentest 2026-12-01, note H11: after a successful one-click update the app carries the Compose labels
// working_dir=/project (the updater calls Compose with --project-directory /project), which the readiness check
// used to compare with the HOST folder behind the /project mount, so the second update was refused until the
// operator ran "docker compose up -d". The check now also accepts the updater's own path, but only together with
// the record of the host folder that was verified earlier (ProjectBinding), so a wrongly mounted /project is
// still refused.
public sealed class ProjectBindingTests
{
    private const string SecondImage = "sha256:7777777777777777777777777777777777777777777777777777777777777777";
    private const string SecondDigest = "sha256:8888888888888888888888888888888888888888888888888888888888888888";
    private const string SecondVersion = "v2026.12.20.0.99";

    private static Task<ComposeContext> Resolve(Scenario s) => ComposeResolver.ResolveAsync(s.Docker, s.Fs, s.Options, Scenario.Hostname, default);

    // A first update that succeeded: the fake Compose writes the labels the real one writes (see FakeDocker).
    private static async Task<Scenario> AfterFirstUpdate()
    {
        var s = new Scenario();
        s.NewVersionMigrates();
        var status = await new UpdateRun(s.Services()).ExecuteAsync(s.Request());
        Assert.Equal(RunStates.Succeeded, status.State);
        Assert.Equal("/project", s.Docker.App().Labels["com.docker.compose.project.working_dir"]);
        Assert.Equal("/project/compose.yaml", s.Docker.App().Labels["com.docker.compose.project.config_files"]);
        return s;
    }

    private static void OfferSecondVersion(Scenario s)
    {
        s.Source_.Add("v2026.12.20.0.99-nightly");
        s.Docker.Registry[Scenario.Repo + ":2026.12.20.0.99"] = Scenario.Image(SecondImage, SecondVersion, SecondDigest);
        s.Probe.Versions[SecondImage] = new AppVersion(SecondVersion, "v2026.12.20", "nightly");
    }

    [Fact]
    public async Task A_second_update_after_a_successful_one_works()
    {
        var s = await AfterFirstUpdate();
        OfferSecondVersion(s);

        // Ready again straight after the first update (this was "updater.project_mismatch" before the fix).
        var heartbeat = new Heartbeat(s.Services());
        await heartbeat.RefreshAsync();
        Assert.True(heartbeat.Ready, heartbeat.NotReadyCode);

        var second = await new UpdateRun(s.Services()).ExecuteAsync(s.Request(from: Scenario.NewVersion, target: SecondVersion));

        Assert.Equal(RunStates.Succeeded, second.State);
        Assert.Equal(SecondImage, s.Docker.App().ImageId);
        Assert.Equal(SecondImage, s.ChannelTagTarget);
    }

    [Fact]
    public async Task A_third_update_in_a_row_works_as_well()
    {
        var s = await AfterFirstUpdate();
        OfferSecondVersion(s);
        Assert.Equal(RunStates.Succeeded, (await new UpdateRun(s.Services()).ExecuteAsync(s.Request(from: Scenario.NewVersion, target: SecondVersion))).State);

        const string thirdImage = "sha256:9999999999999999999999999999999999999999999999999999999999999999";
        const string thirdVersion = "v2026.12.25.0.120";
        s.Source_.Add("v2026.12.25.0.120-nightly");
        s.Docker.Registry[Scenario.Repo + ":2026.12.25.0.120"] = Scenario.Image(thirdImage, thirdVersion, "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");
        s.Probe.Versions[thirdImage] = new AppVersion(thirdVersion, "v2026.12.25", "nightly");

        var third = await new UpdateRun(s.Services()).ExecuteAsync(s.Request(from: SecondVersion, target: thirdVersion));
        Assert.Equal(RunStates.Succeeded, third.State);
        Assert.Equal(thirdImage, s.Docker.App().ImageId);
    }

    [Fact]
    public async Task The_updater_stays_ready_after_an_update_and_after_its_own_restart()
    {
        var s = await AfterFirstUpdate();

        // A restarted or replaced updater is a new process with the same state volume: it still knows the folder.
        var restarted = new Heartbeat(s.Services());
        await restarted.RefreshAsync();
        Assert.True(restarted.Ready, restarted.NotReadyCode);

        var compose = await Resolve(s);
        Assert.Equal("/srv/klarix", compose.ProjectHostDirectory);
        Assert.Equal(["/project/compose.yaml"], compose.Target.Files);
    }

    [Fact]
    public async Task The_self_update_after_a_one_click_update_still_gets_the_host_path_of_the_compose_files()
    {
        var s = await AfterFirstUpdate();
        s.Docker.Registry[Scenario.Repo + "-updater:2026.12.12.0.88"] =
            new(Scenario.NewUpdaterImage, [], [Scenario.Repo + "-updater@" + Scenario.NewDigest],
                new Dictionary<string, string> { ["org.opencontainers.image.version"] = "2026.12.12.0.88", ["org.opencontainers.image.source"] = Scenario.Source });

        var compose = await Resolve(s);
        var helper = await new SelfUpdate(s.Services()).PrepareAsync(compose, Scenario.NewVersion, "3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11", default);

        // The label says /project/compose.yaml; the helper must be given the host's path, not the updater's.
        Assert.NotNull(helper);
        Assert.Equal(["/srv/klarix/compose.yaml"], compose.HostFiles);
        Assert.Contains("/srv/klarix/compose.yaml", helper!.Command);
        Assert.DoesNotContain("/project/compose.yaml", helper.Command);
    }

    // ---------- a foreign project is still refused ----------

    [Fact]
    public async Task A_different_folder_mounted_at_project_is_refused_after_an_update()
    {
        var s = await AfterFirstUpdate();
        // The operator (or a mistake) mounts another folder at /project; the app's label still says "/project".
        s.Docker.Containers[Scenario.SelfId].Mounts[0] = new MountInfo("bind", "/srv/other-project", "/project", null);

        var e = await Assert.ThrowsAsync<StepFailure>(() => Resolve(s));
        Assert.Equal(Codes.ProjectMismatch, e.Code);
        Assert.Contains("/srv/other-project", e.Detail);

        var heartbeat = new Heartbeat(s.Services());
        await heartbeat.RefreshAsync();
        Assert.False(heartbeat.Ready);
        Assert.Equal(Codes.ProjectMismatch, heartbeat.NotReadyCode);
    }

    [Fact]
    public async Task The_updater_path_in_the_label_without_a_record_is_refused()
    {
        // A label "/project" that no updater of this state volume ever verified (state volume lost, or an
        // app container someone created with --project-directory /project by hand).
        var s = new Scenario();
        var app = s.Docker.App();
        app.Labels["com.docker.compose.project.working_dir"] = "/project";
        app.Labels["com.docker.compose.project.config_files"] = "/project/compose.yaml";

        var e = await Assert.ThrowsAsync<StepFailure>(() => Resolve(s));
        Assert.Equal(Codes.ProjectMismatch, e.Code);
        Assert.Contains("docker compose up -d", e.Detail);
    }

    [Fact]
    public async Task A_record_of_another_project_does_not_count()
    {
        var s = new Scenario();
        await Resolve(s);                                                   // records /srv/klarix for project "klarix"
        s.Fs.Put("/state/project-binding.json", """{ "schema": 1, "project": "other", "hostDirectory": "/srv/klarix" }""");
        var app = s.Docker.App();
        app.Labels["com.docker.compose.project.working_dir"] = "/project";
        app.Labels["com.docker.compose.project.config_files"] = "/project/compose.yaml";

        Assert.Equal(Codes.ProjectMismatch, (await Assert.ThrowsAsync<StepFailure>(() => Resolve(s))).Code);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "schema": 2, "project": "klarix", "hostDirectory": "/srv/klarix" }""")]
    [InlineData("""{ "schema": 1, "project": "klarix", "hostDirectory": "" }""")]
    [InlineData("""{ "schema": 1, "project": "klarix", "hostDirectory": "/srv/klarix", "extra": true }""")]
    [InlineData("""{ "schema": 1, "project": "Klarix Prod", "hostDirectory": "/srv/klarix" }""")]
    public async Task A_damaged_record_counts_as_no_record(string content)
    {
        var s = new Scenario();
        s.Fs.Put("/state/project-binding.json", content);
        var app = s.Docker.App();
        app.Labels["com.docker.compose.project.working_dir"] = "/project";
        app.Labels["com.docker.compose.project.config_files"] = "/project/compose.yaml";

        Assert.Equal(Codes.ProjectMismatch, (await Assert.ThrowsAsync<StepFailure>(() => Resolve(s))).Code);
    }

    [Fact]
    public async Task A_foreign_host_label_is_refused_as_before()
    {
        var s = new Scenario();
        var app = s.Docker.App();
        app.Labels["com.docker.compose.project.working_dir"] = "/srv/not-mounted";
        app.Labels["com.docker.compose.project.config_files"] = "/srv/not-mounted/compose.yaml";

        Assert.Equal(Codes.ProjectMismatch, (await Assert.ThrowsAsync<StepFailure>(() => Resolve(s))).Code);
        Assert.False(s.Fs.FileExists("/state/project-binding.json"));   // nothing recorded for a folder that did not match
    }

    [Fact]
    public async Task A_compose_file_outside_the_project_is_refused_in_the_updater_form_too()
    {
        var s = await AfterFirstUpdate();
        s.Docker.App().Labels["com.docker.compose.project.config_files"] = "/etc/compose.yaml";

        Assert.Equal(Codes.ProjectMismatch, (await Assert.ThrowsAsync<StepFailure>(() => Resolve(s))).Code);
    }

    [Fact]
    public async Task The_host_label_records_the_folder_once()
    {
        var s = new Scenario();
        await Resolve(s);
        var first = s.Fs.Text("/state/project-binding.json");
        Assert.NotNull(first);
        Assert.Contains("\"hostDirectory\": \"/srv/klarix\"", first);

        var writes = 0;
        var validate = s.Fs.OnWrite;
        s.Fs.OnWrite = (path, bytes) => { validate?.Invoke(path, bytes); if (path == "/state/project-binding.json") writes++; };
        await Resolve(s);
        Assert.Equal(0, writes);   // unchanged, not rewritten on every readiness check
    }

    [Fact]
    public async Task A_moved_project_folder_is_recorded_again_when_compose_recreated_the_app_there()
    {
        var s = await AfterFirstUpdate();
        // The operator moved the project to another folder and ran "docker compose up -d" there: the app carries the
        // new host path and the updater was recreated with the new mount.
        var app = s.Docker.App();
        app.Labels["com.docker.compose.project.working_dir"] = "/srv/klarix-new";
        app.Labels["com.docker.compose.project.config_files"] = "/srv/klarix-new/compose.yaml";
        s.Docker.Containers[Scenario.SelfId].Mounts[0] = new MountInfo("bind", "/srv/klarix-new", "/project", null);

        var compose = await Resolve(s);
        Assert.Equal("/srv/klarix-new", compose.ProjectHostDirectory);
        Assert.Contains("/srv/klarix-new", s.Fs.Text("/state/project-binding.json"));
    }
}
