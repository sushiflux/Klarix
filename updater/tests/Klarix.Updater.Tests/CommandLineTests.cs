using Klarix.Api.Versioning;
using Klarix.Updater.Database;
using Klarix.Updater.Docker;
using Klarix.Updater.Infrastructure;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;

namespace Klarix.Updater.Tests;

// What the updater actually starts: no secret on any command line, exact argument lists for the helpers (the helper
// container of the "db" verbs runs as the app's user, without network, capabilities or a writable root file system).
public sealed class CommandLineTests
{
    [Fact]
    public async Task Db_helper_command_line_with_a_named_volume_and_a_bind_mounted_backup_folder()
    {
        var s = new Scenario();
        var compose = await ComposeResolver.ResolveAsync(s.Docker, s.Fs, s.Options, Scenario.Hostname, default);
        var target = DataMounts.Resolve(compose, s.Options);
        Assert.Equal(new DataStoreTarget("klarix", Scenario.SelfImage, "1000:1000", Scenario.DataMount, Scenario.BackupsMount), target);

        var helper = SqliteFileStore.Helper(s.Options, target, ["backup", "klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-140500.db"]);
        Assert.Equal([
            "run", "--rm", "--pull", "never", "--name", "klarix-updater-db",
            "--network", "none", "--read-only", "--cap-drop", "ALL", "--security-opt", "no-new-privileges:true",
            "--user", "1000:1000", "--tmpfs", "/tmp",
            "--mount", "type=volume,src=klarix_data,dst=/data",
            "--mount", "type=bind,src=/srv/klarix/backups,dst=/backups",
            "--label", "com.klarix.updater.helper=db",
            "--entrypoint", "/app/klarix-updater", Scenario.SelfImage,
            "db", "backup", "klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-140500.db"], DockerCli.RunArgs(helper));
    }

    [Fact]
    public async Task Db_helper_follows_a_bind_mounted_data_folder_at_DATA_PATH_and_the_app_defaults_for_the_user()
    {
        var s = new Scenario();
        var app = s.Docker.App();
        app.Env.Remove("PUID");
        app.Env.Remove("PGID");
        app.Env["DATA_PATH"] = "/srv/data";
        app.Mounts[0] = new MountInfo("bind", "/mnt/user/appdata/klarix", "/srv/data", null);
        var compose = await ComposeResolver.ResolveAsync(s.Docker, s.Fs, s.Options, Scenario.Hostname, default);
        var target = DataMounts.Resolve(compose, s.Options);
        Assert.Equal("99:100", target.User);
        Assert.Equal("type=bind,src=/mnt/user/appdata/klarix,dst=/data", target.DataMount);
        Assert.True(DataMounts.IsMount(target.DataMount, "/data"));
    }

    [Theory]
    [InlineData("puid0", "app_user_invalid")]
    [InlineData("puid_text", "app_user_invalid")]
    [InlineData("no_data_mount", "data_mount_missing")]
    [InlineData("comma_in_path", "data_mount_unsupported")]
    [InlineData("tmpfs_data", "data_mount_missing")]
    [InlineData("no_backups_mount", "backups_mount_missing")]
    public async Task Db_helper_target_refuses_what_cannot_be_handed_over_safely(string change, string reason)
    {
        var s = new Scenario();
        var app = s.Docker.App();
        var self = s.Docker.Containers[Scenario.SelfId];
        switch (change)
        {
            case "puid0": app.Env["PUID"] = "0"; break;
            case "puid_text": app.Env["PGID"] = "100; rm -rf /"; break;
            case "no_data_mount": app.Mounts.RemoveAt(0); break;
            case "comma_in_path": app.Mounts[0] = new MountInfo("bind", "/srv/a,dst=/etc", "/data", null); break;
            case "tmpfs_data": app.Mounts[0] = new MountInfo("tmpfs", null, "/data", null); break;
            case "no_backups_mount": self.Mounts.RemoveAll(m => m.Destination == "/backups"); break;
        }
        var compose = await ComposeResolver.ResolveAsync(s.Docker, s.Fs, s.Options, Scenario.Hostname, default);
        var ex = Assert.Throws<DatabaseException>(() => DataMounts.Resolve(compose, s.Options));
        Assert.Equal(reason, ex.Reason);
    }

    [Theory]
    [InlineData("type=volume,src=klarix_data,dst=/data", true)]
    [InlineData("type=bind,src=/srv/klarix data,dst=/data", true)]
    [InlineData("type=bind,src=/srv/../etc,dst=/data", false)]
    [InlineData("type=bind,src=/srv/x',dst=/data", false)]
    [InlineData("type=volume,src=klarix_data,dst=/data,readonly", false)]
    [InlineData("type=volume,src=-x,dst=/data", false)]
    [InlineData("type=bind,src=relative,dst=/data", false)]
    [InlineData("type=volume,src=klarix_data,dst=/etc", false)]
    public void Mount_values_read_back_from_a_record_are_checked(string value, bool valid) =>
        Assert.Equal(valid, DataMounts.IsMount(value, "/data"));

    [Fact]
    public async Task Docker_gets_no_secret()
    {
        var runner = new FakeProcessRunner { Answer = _ => new ProcessResult(0, "[]", "", false) };
        var docker = new DockerCli(runner, UpdaterOptions.DefaultDockerEnvironment());
        var target = new ComposeTarget("klarix", "/project", ["/project/compose.yaml"], []);
        await docker.ServerVersionAsync();
        await docker.FindContainersAsync("klarix", "klarix");
        await docker.PullAsync(Scenario.Repo + ":2026.12.12.0.88");
        await docker.TagAsync(Scenario.NewImage, Scenario.Repo + ":nightly");
        await docker.StopAsync(Scenario.AppId);
        await docker.ComposeUpAsync(target, "klarix");

        foreach (var spec in runner.Started)
        {
            Assert.Equal("/usr/local/bin/docker", spec.FileName);
            Assert.DoesNotContain(spec.Environment.Keys, k => k.StartsWith("PG", StringComparison.Ordinal));
            Assert.DoesNotContain(spec.Arguments, a => a.Contains(Scenario.Password, StringComparison.Ordinal));
        }
        Assert.Equal(["compose", "--project-name", "klarix", "--project-directory", "/project", "--file", "/project/compose.yaml",
            "up", "--detach", "--no-deps", "--force-recreate", "--pull", "never", "--", "klarix"], runner.Started.Last().Arguments);
    }

    [Fact]
    public async Task A_whole_run_never_puts_the_password_on_a_command_line()
    {
        // The scenario's app container carries a secret in its environment (as a real one does); nothing of that may end
        // up in an argument of a helper container.
        var s = new Scenario();
        s.Docker.Registry["ghcr.io/sushiflux/klarix-updater:2026.12.12.0.88"] =
            new(Scenario.NewUpdaterImage, [], ["ghcr.io/sushiflux/klarix-updater@" + Scenario.NewDigest],
                new Dictionary<string, string> { ["org.opencontainers.image.version"] = "2026.12.12.0.88", ["org.opencontainers.image.source"] = Scenario.Source });
        await new UpdateRun(s.Services()).ExecuteAsync(s.Request());
        Assert.NotEmpty(s.Docker.Helpers);
        foreach (var helper in s.Docker.Helpers)
            Assert.DoesNotContain(DockerCli.RunArgs(helper), a => a.Contains(Scenario.Password, StringComparison.Ordinal));
        Assert.DoesNotContain(s.Docker.Calls, c => c.Contains(Scenario.Password, StringComparison.Ordinal));
        Assert.DoesNotContain(s.Data.Calls, c => c.Contains(Scenario.Password, StringComparison.Ordinal));
    }

    [Fact]
    public void Reboot_probe_runs_unprivileged_without_network()
    {
        var args = DockerCli.RunArgs(Preflight.RebootProbe(Scenario.SelfImage, new UpdaterOptions()));
        Assert.Equal([
            "run", "--rm", "--pull", "never", "--network", "none", "--read-only", "--cap-drop", "ALL",
            "--security-opt", "no-new-privileges:true", "--user", "65534:65534",
            "--mount", "type=bind,src=/run,dst=/hostrun,readonly",
            "--entrypoint", "/app/klarix-updater", Scenario.SelfImage, "probe-reboot"], args);
    }

    [Fact]
    public void Self_replace_helper_command_line()
    {
        var helper = SelfUpdate.Helper(new UpdaterOptions(), Scenario.NewUpdaterImage, "klarix", "updater", "/srv/klarix",
            ["/srv/klarix/compose.yaml", "/srv/klarix/compose.override.yaml"], "/var/run/docker.sock", "klarix_updater_state",
            new OwnIdentity("1000", "1000", ["998"]), "3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11");
        Assert.Equal([
            "run", "--pull", "never", "--detach", "--name", "klarix-updater-replace-3f0c9a52",
            "--network", "none", "--read-only", "--cap-drop", "ALL", "--security-opt", "no-new-privileges:true",
            "--user", "1000:1000", "--group-add", "998", "--tmpfs", "/tmp",
            "--mount", "type=bind,src=/var/run/docker.sock,dst=/var/run/docker.sock",
            "--mount", "type=bind,src=/srv/klarix,dst=/srv/klarix,readonly",
            "--mount", "type=volume,src=klarix_updater_state,dst=/state,readonly",
            "--env", "HOME=/tmp", "--env", "DOCKER_CONFIG=/tmp/.docker",
            "--label", "com.klarix.updater.helper=self-replace",
            "--entrypoint", "/app/klarix-updater", Scenario.NewUpdaterImage,
            "self-replace", "--project", "klarix", "--service", "updater", "--project-dir", "/srv/klarix",
            "--file", "/srv/klarix/compose.yaml", "--file", "/srv/klarix/compose.override.yaml", "--lock", "/state/lock"],
            DockerCli.RunArgs(helper));

        // The helper parses exactly what the updater passes.
        var parsed = SelfReplace.Parse(helper.Command.Skip(1).ToList())!;
        Assert.Equal(new SelfReplaceArgs("klarix", "updater", "/srv/klarix", parsed.Files, "/state/lock"), parsed);
        Assert.Equal(["/srv/klarix/compose.yaml", "/srv/klarix/compose.override.yaml"], parsed.Files);
    }

    [Theory]
    [InlineData("--project", "Klarix Prod")]
    [InlineData("--project-dir", "relative/path")]
    [InlineData("--project-dir", "/srv/../etc")]
    [InlineData("--file", "/etc/compose.yaml")]
    [InlineData("--evil", "x")]
    public void Self_replace_refuses_bad_arguments(string option, string value)
    {
        var args = new Dictionary<string, string>
        {
            ["--project"] = "klarix", ["--service"] = "updater", ["--project-dir"] = "/srv/klarix",
            ["--file"] = "/srv/klarix/compose.yaml", ["--lock"] = "/state/lock",
        };
        args[option] = value;
        Assert.Null(SelfReplace.Parse(args.SelectMany(kv => new[] { kv.Key, kv.Value }).ToList()));
    }

    [Fact]
    public async Task Self_replace_waits_for_the_lock_then_recreates_only_the_updater()
    {
        var s = new Scenario();
        s.Fs.Put("/state/lock", "x");
        s.Clock.OnDelay = () => { if (s.Clock.Delays == 3) s.Fs.DeleteFile("/state/lock"); };
        s.Docker.Containers[Scenario.SelfId].Mounts.Clear();
        s.Docker.ComposeConfig = new ComposeServiceConfig([]);
        s.Docker.ComposeConfigByService.Clear();
        s.Docker.Tags["ghcr.io/sushiflux/klarix-updater:nightly"] = Scenario.SelfImage;
        var output = new StringWriter();
        var args = SelfReplace.Parse(["--project", "klarix", "--service", "updater", "--project-dir", "/srv/klarix",
            "--file", "/srv/klarix/compose.yaml", "--lock", "/state/lock"])!;
        var exit = await new SelfReplace(s.Docker, s.Fs, s.Clock, output).RunAsync(args);
        Assert.Equal(0, exit);
        Assert.Equal(3, s.Clock.Delays);
        Assert.Contains("compose_up klarix/updater", s.Docker.Calls);
        Assert.DoesNotContain(s.Docker.Calls, c => c == "compose_up klarix/klarix");
    }

    [Fact]
    public async Task Self_update_is_skipped_on_a_windows_project_path()
    {
        var s = new Scenario();
        s.Docker.Containers[Scenario.SelfId].Mounts[0] = new MountInfo("bind", @"D:\Stacks\Example\klarix", "/project", null);
        var app = s.Docker.App();
        app.Labels["com.docker.compose.project.working_dir"] = @"D:\Stacks\Example\klarix";
        app.Labels["com.docker.compose.project.config_files"] = @"D:\Stacks\Example\klarix\compose.yaml";
        var compose = await ComposeResolver.ResolveAsync(s.Docker, s.Fs, s.Options, Scenario.Hostname, default);
        Assert.Null(await new SelfUpdate(s.Services()).PrepareAsync(compose, Scenario.NewVersion, "3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11", default));
        Assert.Contains("übersprungen", s.Stdout.ToString());
        Assert.DoesNotContain(s.Docker.Calls, c => c.StartsWith("pull", StringComparison.Ordinal));
    }

    [Fact]
    public void Identity_is_read_from_proc_status()
    {
        var id = Program.ParseIdentity("Name:\tklarix-updater\nUid:\t1000\t1000\t1000\t1000\nGid:\t1000\t1000\t1000\t1000\nGroups:\t998 1000 \n")!;
        Assert.Equal(new OwnIdentity("1000", "1000", id.Groups), id);
        Assert.Equal(["998"], id.Groups);
        Assert.Null(Program.ParseIdentity("Uid:\tx\n"));
    }
}
