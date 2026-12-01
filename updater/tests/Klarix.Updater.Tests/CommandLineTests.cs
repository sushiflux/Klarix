using Klarix.Api.Versioning;
using Klarix.Updater.Database;
using Klarix.Updater.Docker;
using Klarix.Updater.Infrastructure;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;

namespace Klarix.Updater.Tests;

// What the updater actually starts: no secret on any command line, the password only in the environment
// of the PostgreSQL tools, docker without any database variable, exact argument lists for the helpers.
public sealed class CommandLineTests
{
    private static readonly Dictionary<string, string> DbEnv = new()
    {
        ["PATH"] = "/usr/bin", ["PGHOST"] = "postgres", ["PGUSER"] = "klarix", ["PGPASSWORD"] = Scenario.Password,
    };

    // Answers like the real tools would, enough for every PgTools method to finish.
    private static ProcessResult PgAnswer(ProcessSpec spec)
    {
        var sql = string.Join(" ", spec.Arguments);
        var stdout = spec.FileName.EndsWith("pg_dump", StringComparison.Ordinal) && spec.Arguments.Contains("--version") ? "pg_dump (PostgreSQL) 19.0\n"
            : sql.Contains("server_version_num", StringComparison.Ordinal) ? "190000\u001ft\u001fklarix\u001f52428800\n"
            : sql.Contains("to_regclass", StringComparison.Ordinal) ? "t\n"
            : sql.Contains("\"MigrationId\"", StringComparison.Ordinal) ? "20261101000000_Initial\n"
            : sql.Contains("datlocprovider", StringComparison.Ordinal) ? "UTF8\u001fc\u001fen_US.utf8\u001fen_US.utf8\u001f\n"
            : sql.Contains("query_to_xml", StringComparison.Ordinal) ? "public.Accounts\u001f4\n"
            : sql.Contains("FROM pg_database ORDER BY", StringComparison.Ordinal) ? "klarix\nklarix_rollback\npostgres\n"
            : spec.Arguments.Contains("--list") ? ";\n; header\n1; 2615 2200 SCHEMA - public\n"
            : spec.Arguments.Contains("--schema-only") ? "\\restrict abc\nCREATE TABLE x();\n\\unrestrict abc\n"
            : "";
        return new ProcessResult(0, stdout, "", false);
    }

    [Fact]
    public async Task Database_tools_get_the_password_only_through_the_environment()
    {
        var runner = new FakeProcessRunner { Answer = PgAnswer };
        var pg = new PgTools(runner, DbEnv, "postgres");
        await pg.InspectAsync("klarix");
        await pg.FingerprintAsync("klarix");
        await pg.DumpAsync("klarix", "/backups/x.dump.tmp");
        await pg.ListDumpAsync("/backups/x.dump.tmp");
        await pg.ExistsAsync("klarix_rollback");
        await pg.DropAsync("klarix_rollback");
        await pg.CreateLikeAsync("klarix_rollback", "klarix");
        await pg.RestoreAsync("/backups/x.dump.tmp", "klarix_rollback");
        await pg.RowCountsAsync("klarix");
        await pg.SwapAsync("klarix", "klarix_rollback", "klarix_failed_20261201140500");

        Assert.True(runner.Started.Count >= 12);
        foreach (var spec in runner.Started)
        {
            Assert.DoesNotContain(spec.Arguments, a => a.Contains(Scenario.Password, StringComparison.Ordinal));
            // No "--password=" style option or connection string either; "--no-password" is the only allowed mention.
            Assert.DoesNotContain(spec.Arguments, a => a.Contains("password", StringComparison.OrdinalIgnoreCase) && a != "--no-password");
            Assert.Equal(Scenario.Password, spec.Environment["PGPASSWORD"]);
            Assert.StartsWith("/usr/local/bin/", spec.FileName);
        }
        // Every psql call: no startup file, never a password prompt, stop at the first error.
        Assert.All(runner.Started.Where(x => x.FileName.EndsWith("psql", StringComparison.Ordinal)), x =>
        {
            Assert.Contains("-X", x.Arguments);
            Assert.Contains("--no-password", x.Arguments);
            Assert.Contains("ON_ERROR_STOP=1", x.Arguments);
        });
        Assert.Contains(runner.Started, x => x.Arguments.SequenceEqual(["--single-transaction", "--exit-on-error", "--no-owner", "--dbname", "klarix_rollback", "--", "/backups/x.dump.tmp"]));
        Assert.Contains(runner.Started, x => x.Arguments.SequenceEqual(["--format=custom", "--no-owner", "--file", "/backups/x.dump.tmp", "--dbname", "klarix"]));
    }

    [Fact]
    public async Task Swap_terminates_sessions_and_renames_in_order()
    {
        var runner = new FakeProcessRunner { Answer = PgAnswer };
        await new PgTools(runner, DbEnv, "postgres").SwapAsync("klarix", "klarix_rollback", "klarix_failed_20261201140500");
        var swap = runner.Started.Last();
        var commands = swap.Arguments.Select((a, i) => (a, i)).Where(x => x.i > 0 && swap.Arguments[x.i - 1] == "--command").Select(x => x.a).ToList();
        Assert.Equal(3, commands.Count);
        Assert.Contains("pg_terminate_backend", commands[0]);
        Assert.Equal("ALTER DATABASE \"klarix\" RENAME TO \"klarix_failed_20261201140500\"", commands[1]);
        Assert.Equal("ALTER DATABASE \"klarix_rollback\" RENAME TO \"klarix\"", commands[2]);
        Assert.Equal("postgres", swap.Arguments[swap.Arguments.ToList().IndexOf("--dbname") + 1]);
    }

    [Fact]
    public void Schema_hash_ignores_the_random_restrict_lines()
    {
        Assert.Equal(PgTools.SchemaHash("\\restrict aaa\nCREATE TABLE x();\n\\unrestrict aaa\n"),
                     PgTools.SchemaHash("\\restrict bbb\nCREATE TABLE x();\n\\unrestrict bbb\n"));
        Assert.NotEqual(PgTools.SchemaHash("CREATE TABLE x();"), PgTools.SchemaHash("CREATE TABLE y();"));
    }

    [Fact]
    public async Task Docker_gets_no_database_variable_and_no_secret()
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
        // The scenario's app container carries DB_PASSWORD in its environment (as a real one does); nothing
        // of that may end up in an argument of a helper container.
        var s = new Scenario();
        s.Docker.Registry["ghcr.io/sushiflux/klarix-updater:2026.12.12.0.88"] =
            new(Scenario.NewUpdaterImage, [], ["ghcr.io/sushiflux/klarix-updater@" + Scenario.NewDigest],
                new Dictionary<string, string> { ["org.opencontainers.image.version"] = "2026.12.12.0.88", ["org.opencontainers.image.source"] = Scenario.Source });
        await new UpdateRun(s.Services()).ExecuteAsync(s.Request());
        Assert.NotEmpty(s.Docker.Helpers);
        foreach (var helper in s.Docker.Helpers)
            Assert.DoesNotContain(DockerCli.RunArgs(helper), a => a.Contains(Scenario.Password, StringComparison.Ordinal));
        Assert.DoesNotContain(s.Docker.Calls, c => c.Contains(Scenario.Password, StringComparison.Ordinal));
        Assert.DoesNotContain(s.Db.Calls, c => c.Contains(Scenario.Password, StringComparison.Ordinal));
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
