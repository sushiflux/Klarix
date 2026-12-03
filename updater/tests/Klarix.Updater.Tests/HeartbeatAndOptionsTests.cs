using System.Text;
using Klarix.Api.Versioning;
using Klarix.Updater.Docker;
using Klarix.Updater.Infrastructure;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;

namespace Klarix.Updater.Tests;

public sealed class HeartbeatTests
{
    [Fact]
    public async Task Ready_heartbeat_is_valid_for_the_app()
    {
        var s = new Scenario();
        var heartbeat = new Heartbeat(s.Services());
        await heartbeat.RefreshAsync();
        heartbeat.Write();
        var parsed = UpdateProtocol.ParseHeartbeat(s.Fs.Text("/update/updater.json"));
        Assert.True(parsed.IsValid, parsed.Error?.ToString());
        var h = parsed.Value!;
        Assert.True(h.Ready);
        Assert.True(h.DockerOk);
        // Protocol 2 (SQLite): an app of protocol 1 reads this as updater_too_new, an app of protocol 2 accepts it.
        Assert.Equal(2, h.Protocol);
        Assert.Equal(UpdateProtocol.Version, h.Protocol);
        Assert.Equal(UpdateProtocol.Version, h.Schema);
        Assert.Equal("klarix", h.Project);
        Assert.Equal("nightly", h.ChannelTag);
        Assert.Equal(Scenario.OldVersion, h.Version);
        Assert.Null(h.NotReadyCode);
    }

    [Theory]
    [InlineData("docker", "updater.docker_unreachable")]
    [InlineData("mounts", "updater.mounts_differ")]
    [InlineData("pinned", "updater.image_pinned")]
    [InlineData("config", "updater.project_mismatch")]
    [InlineData("data", "updater.db_unreachable")]
    public async Task Not_ready_heartbeat_names_the_reason(string what, string code)
    {
        var s = new Scenario();
        switch (what)
        {
            case "docker": s.Docker.Reachable = false; break;
            case "mounts": s.Docker.ComposeConfig = new ComposeServiceConfig([new ComposeMount("bind", "/project/data", "/data")]); break;
            case "pinned": s.Docker.App().Labels.Clear(); s.Docker.Containers[Scenario.AppId] = new FakeDocker.Container
                {
                    Id = Scenario.AppId, Project = "klarix", Service = "klarix", ConfigImage = Scenario.Repo + ":2026.12.1.0.1", ImageId = Scenario.OldImage,
                };
                break;
            case "config": s.Options = s.Options with { ConfigurationError = "KLARIX_SERVICE" }; break;
            case "data": s.Docker.App().Env["PUID"] = "0"; break;
        }
        var heartbeat = new Heartbeat(s.Services());
        await heartbeat.RefreshAsync();
        heartbeat.Write();
        var h = UpdateProtocol.ParseHeartbeat(s.Fs.Text("/update/updater.json")).Value!;
        Assert.False(h.Ready);
        Assert.Equal(code, h.NotReadyCode);
        Assert.Equal(what != "docker", h.DockerOk);
    }

    [Fact]
    public async Task Healthcheck_needs_a_fresh_heartbeat()
    {
        var s = new Scenario();
        Assert.Equal(1, Program.HealthCheck(s.Fs, s.Options, s.Clock.UtcNow));
        var heartbeat = new Heartbeat(s.Services());
        await heartbeat.RefreshAsync();
        heartbeat.Write();
        Assert.Equal(0, Program.HealthCheck(s.Fs, s.Options, s.Clock.UtcNow.AddSeconds(60)));
        Assert.Equal(1, Program.HealthCheck(s.Fs, s.Options, s.Clock.UtcNow.AddSeconds(91)));
        s.Fs.Put("/update/updater.json", "{\"schema\":1}");
        Assert.Equal(1, Program.HealthCheck(s.Fs, s.Options, s.Clock.UtcNow));
    }

    [Fact]
    public void Reboot_probe_looks_for_the_debian_marker()
    {
        var dir = Directory.CreateTempSubdirectory("klarix-updater-test-");
        try
        {
            Assert.Equal(0, Program.ProbeReboot(dir.FullName));
            File.WriteAllText(Path.Combine(dir.FullName, "reboot-required"), "");
            Assert.Equal(Preflight.RebootPendingExitCode, Program.ProbeReboot(dir.FullName));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task Startup_writes_heartbeat_after_recovery()
    {
        var s = new Scenario();
        s.Fs.Put("/state/lock", "not-a-run\n");
        using var cts = new CancellationTokenSource();
        s.Clock.OnDelay = () => cts.Cancel();
        await new UpdaterService(s.Services()).RunAsync(cts.Token);
        Assert.False(s.Fs.FileExists("/state/lock"));
        Assert.True(UpdateProtocol.ParseHeartbeat(s.Fs.Text("/update/updater.json")).IsValid);
        Assert.Contains("startet", s.Stdout.ToString());
    }
}

public sealed class OptionsTests
{
    private static UpdaterOptions From(Dictionary<string, string> env, string? versionFile = "v2026.12.12\nv2026.12.12.0.88\n")
    {
        var dir = Directory.CreateTempSubdirectory("klarix-updater-test-");
        try
        {
            if (versionFile is not null) File.WriteAllText(Path.Combine(dir.FullName, "version.txt"), versionFile);
            return UpdaterOptions.FromEnvironment(n => env.GetValueOrDefault(n), dir.FullName);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Defaults_and_environment()
    {
        var o = From(new()
        {
            // A compose file of the PostgreSQL time still hands the PG* variables over: they are not needed any more, not
            // passed on, and the password is still kept out of the logs.
            ["KLARIX_CHANNEL"] = "nightly", ["PGPASSWORD"] = Scenario.Password,
            ["PGHOST"] = "postgres", ["UPDATER_HEALTH_TIMEOUT"] = "90", ["HOME"] = "/root", ["AWS_SECRET"] = "nope",
        });
        Assert.Null(o.ConfigurationError);
        Assert.Equal("v2026.12.12.0.88", o.OwnVersion);
        Assert.Equal(BuildChannel.Nightly, o.OwnChannel);
        Assert.Equal(TimeSpan.FromSeconds(90), o.HealthTimeout);
        Assert.Equal("ghcr.io/sushiflux/klarix", o.ImageRepository);
        Assert.Equal("https://github.com/sushiflux/Klarix", o.ExpectedImageSource);
        Assert.Equal("https://api.github.com", o.ApiBase);
        Assert.DoesNotContain(o.DockerEnvironment.Keys, k => k.StartsWith("PG", StringComparison.Ordinal) || k == "AWS_SECRET");
        Assert.Equal([Scenario.Password], o.Secrets);
    }

    [Fact]
    public void No_database_variable_is_needed_any_more() =>
        Assert.Null(From(new() { ["KLARIX_CHANNEL"] = "nightly" }).ConfigurationError);

    [Fact]
    public void Release_build_reports_its_three_segment_version() =>
        Assert.Equal("v2026.12.12", From(new() { ["KLARIX_CHANNEL"] = "release" }).OwnVersion);

    [Theory]
    [InlineData("KLARIX_SERVICE", "Klarix App")]
    [InlineData("UPDATER_IMAGE_REPOSITORY", "ghcr.io/x/y:tag")]
    [InlineData("UPDATER_HEALTH_TIMEOUT", "5")]
    public void Bad_values_are_reported(string name, string value)
    {
        var env = new Dictionary<string, string> { [name] = value };
        Assert.Contains(name, From(env).ConfigurationError);
    }

    [Fact]
    public void Missing_version_file_is_reported() =>
        Assert.Contains("version.txt", From(new(), null).ConfigurationError);

    [Theory]
    [InlineData("https://mirror.example.org/", false, "https://mirror.example.org")]
    [InlineData("http://127.0.0.1:5329", false, "http://127.0.0.1:5329")]
    [InlineData("http://feed", false, "https://api.github.com")]
    [InlineData("http://feed", true, "http://feed")]
    [InlineData("ftp://feed", true, "https://api.github.com")]
    [InlineData("https://user:pw@mirror.example.org", false, "https://api.github.com")]
    [InlineData("http://user:pw@127.0.0.1:5329", true, "https://api.github.com")]
    [InlineData("https://mirror.example.org/?token=abc", false, "https://api.github.com")]
    [InlineData("https://mirror.example.org?", false, "https://api.github.com")]
    [InlineData("https://mirror.example.org/#frag", false, "https://api.github.com")]
    [InlineData("not an address", false, "https://api.github.com")]
    [InlineData("", false, "https://api.github.com")]
    public void Release_source_address_rule(string configured, bool allowHttp, string expected) =>
        Assert.Equal(expected, UpdaterOptions.ResolveApiBase(configured, allowHttp));

    // Same table as the app's test "The_release_source_address_follows_the_shared_rule" and the same reading
    // of the switch: only the value 1 turns it on, in the app and here.
    [Theory]
    [InlineData("1", true)]
    [InlineData(" 1 ", true)]
    [InlineData("true", false)]
    [InlineData("True", false)]
    [InlineData("0", false)]
    [InlineData("", false)]
    public void The_http_test_switch_is_on_only_for_the_value_1(string value, bool on)
    {
        var env = new Dictionary<string, string>
        {
            ["UPDATE_API_BASE"] = "http://feed", ["KLARIX_UPDATE_SOURCE_ALLOW_HTTP"] = value,
        };
        var o = From(env);
        Assert.Equal(on, o.AllowHttpSource);
        Assert.Equal(on ? "http://feed" : "https://api.github.com", o.ApiBase);
    }

    [Fact]
    public void E2e_image_repository_is_accepted() =>
        Assert.Equal("localhost:5329/klarix",
            From(new() { ["UPDATER_IMAGE_REPOSITORY"] = "localhost:5329/klarix" }).ImageRepository);
}

public sealed class TextTests
{
    [Fact]
    public void Params_are_single_plain_lines_of_at_most_200_characters()
    {
        Assert.Equal("a b c", Text.Param("a\nb\u0007c"));
        Assert.Equal(200, Text.Param(new string('x', 500)).Length);
        Assert.Equal("x y", Text.Param("x‮y"[..1] + " y"));
        Assert.DoesNotContain('‮', Text.Param("evil‮txt"));
    }

    [Fact]
    public void Detail_keeps_the_end_and_line_breaks()
    {
        var detail = Text.Detail(new string('a', 9000) + "\nthe cause");
        Assert.True(detail.Length <= 8192);
        Assert.EndsWith("\nthe cause", detail);
        Assert.Equal("line1\nline2", Text.Detail("line1\r\nline2"));
    }

    [Fact]
    public void Step_failure_produces_an_error_the_protocol_accepts()
    {
        var f = StepFailure.WithDetail(Codes.PullFailed, "denied: " + Scenario.Password + "\n\u0000", Scenario.Repo + ":2026.12.12.0.88", "exit_1");
        var error = f.ToRunError("run.log", t => t.Replace(Scenario.Password, "***", StringComparison.Ordinal));
        Assert.DoesNotContain(Scenario.Password, error.Detail);
        var status = new UpdateRunStatus(1, "3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11", "failed", "pull", 3, 9, 10, [], Scenario.OldVersion, Scenario.NewVersion,
            null, null, false, null, null, null, DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow, error);
        Assert.Null(UpdateProtocol.Validate(status));
    }
}

public sealed class LocalFileSystemTests
{
    [Fact]
    public void Atomic_write_create_new_and_size_limit()
    {
        var dir = Directory.CreateTempSubdirectory("klarix-updater-test-");
        try
        {
            var fs = new LocalFileSystem();
            var path = Path.Combine(dir.FullName, "status.json");
            fs.WriteAtomic(path, Encoding.UTF8.GetBytes("one"));
            fs.WriteAtomic(path, Encoding.UTF8.GetBytes("two"));
            Assert.Equal("two", File.ReadAllText(path));
            Assert.Single(Directory.GetFiles(dir.FullName));   // no temp file left behind

            var lockPath = Path.Combine(dir.FullName, "lock");
            Assert.True(fs.TryCreateNew(lockPath, [1]));
            Assert.False(fs.TryCreateNew(lockPath, [2]));

            Assert.Throws<FileTooLargeException>(() => fs.ReadAllBytes(path, 2));
            Assert.Equal("two", Encoding.UTF8.GetString(fs.ReadAllBytes(path, 3)));
            Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("two"u8)), fs.Sha256Hex(path));

            var moved = Path.Combine(dir.FullName, "moved.json");
            fs.Move(path, moved);
            Assert.Throws<FileNotFoundException>(() => fs.Move(path, moved));
        }
        finally { dir.Delete(true); }
    }
}
