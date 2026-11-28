using Klarix.Api.Tests.Support;
using Klarix.Api.Versioning;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Klarix.Api.Tests.Versioning;

public sealed class StubHostEnvironment(string environment = "Production") : IHostEnvironment
{
    public string EnvironmentName { get; set; } = environment;
    public string ApplicationName { get; set; } = "Klarix.Api";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}

// version.txt: line 1 "vYear.Month.Commit", line 2 the five-segment id; the channel comes from KLARIX_CHANNEL.
[Collection(BaseDirectoryCollection.Name)]
public class VersionServiceTests
{
    private static VersionService Create(string? channel = null, string environment = "Production", CapturingLogger<VersionService>? log = null) =>
        new(new StubHostEnvironment(environment),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["KLARIX_CHANNEL"] = channel }).Build(),
            log ?? new CapturingLogger<VersionService>());

    // ---------- the real file ----------

    [Fact]
    public void The_shipped_version_file_has_two_lines_and_the_five_segment_id_extends_the_release_version()
    {
        var lines = File.ReadAllLines(Path.Combine(RepoPaths.Root, "version.txt")).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();

        Assert.Equal(2, lines.Length);
        Assert.Matches(@"^v\d{4}\.\d{1,2}\.\d+$", lines[0]);
        Assert.Matches(@"^v\d{4}\.\d{1,2}\.\d+\.\d+\.\d+$", lines[1]);
        Assert.StartsWith(lines[0] + ".", lines[1]);
        Assert.True(VersionId.TryParse(lines[1], out _));
    }

    [Fact]
    public void The_version_file_is_copied_next_to_the_binaries_unchanged()
    {
        var shipped = File.ReadAllText(Path.Combine(RepoPaths.Root, "version.txt"));
        var copy = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "version.txt"));
        Assert.Equal(shipped, copy);

        var svc = Create();
        Assert.True(svc.FileFound);
        Assert.NotEqual("v0.0.0", svc.Release);
    }

    // ---------- file handling ----------

    [Fact]
    public void Both_lines_are_read_into_Release_Five_and_Parsed()
    {
        using var _ = new BaseDirFile("version.txt", "v2026.11.12\nv2026.11.12.13.557\n");
        var svc = Create();

        Assert.True(svc.FileFound);
        Assert.Equal("v2026.11.12", svc.Release);
        Assert.Equal("v2026.11.12.13.557", svc.Five);
        Assert.Equal(new VersionId(2026, 11, 12, 13, 557), svc.Parsed);
    }

    [Fact]
    public void Windows_line_endings_and_blank_lines_do_not_matter()
    {
        using var _ = new BaseDirFile("version.txt", "\r\nv2026.11.12\r\n\r\nv2026.11.12.13.557\r\n");
        var svc = Create();
        Assert.Equal("v2026.11.12", svc.Release);
        Assert.Equal("v2026.11.12.13.557", svc.Five);
    }

    [Fact]
    public void A_missing_leading_v_is_added()
    {
        using var _ = new BaseDirFile("version.txt", "2026.11.12\n2026.11.12.13.557");
        var svc = Create();
        Assert.Equal("v2026.11.12", svc.Release);
        Assert.Equal("v2026.11.12.13.557", svc.Five);
    }

    [Fact]
    public void Without_the_second_line_the_release_version_is_shown_for_both()
    {
        using var _ = new BaseDirFile("version.txt", "v2026.11.12\n");
        var svc = Create();
        Assert.Equal("v2026.11.12", svc.Five);
        Assert.Equal(new VersionId(2026, 11, 12, 0, 0), svc.Parsed);
    }

    [Fact]
    public void An_invalid_second_line_is_ignored_in_favour_of_the_release_version()
    {
        using var _ = new BaseDirFile("version.txt", "v2026.11.12\nsomething else\n");
        Assert.Equal("v2026.11.12", Create().Five);
    }

    [Theory]
    [InlineData(null)]                              // file missing
    [InlineData("")]
    [InlineData("\n\n")]
    [InlineData("not a version\n")]
    [InlineData("v2026.11.12.13.557\n")]            // the first line must be the three-segment release version
    public void A_missing_or_invalid_file_falls_back_to_v0_0_0_and_logs_a_warning(string? content)
    {
        using var _ = new BaseDirFile("version.txt", content);
        var log = new CapturingLogger<VersionService>();
        var svc = Create(log: log);

        Assert.False(svc.FileFound);
        Assert.Equal("v0.0.0", svc.Release);
        Assert.Equal("v0.0.0.0.0", svc.Five);
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("version.txt"));
    }

    // ---------- channel ----------

    [Theory]
    [InlineData(null, BuildChannel.Dev)]
    [InlineData("", BuildChannel.Dev)]
    [InlineData("dev", BuildChannel.Dev)]
    [InlineData("nightly", BuildChannel.Nightly)]
    [InlineData("beta", BuildChannel.Beta)]
    [InlineData("release", BuildChannel.Release)]
    [InlineData("  BETA  ", BuildChannel.Beta)]
    [InlineData("Release", BuildChannel.Release)]
    public void KLARIX_CHANNEL_decides_the_channel(string? setting, BuildChannel expected)
    {
        using var _ = new BaseDirFile("version.txt", "v2026.11.12\nv2026.11.12.13.557\n");
        Assert.Equal(expected, Create(setting).Channel);
    }

    // Transition: the variable had another name before the product rename; operators and older installers may still
    // set it. The literal names are the contract, so they are spelled out here and not taken from the constants.
    [Theory]
    [InlineData(null, "beta", BuildChannel.Beta)]                   // only the old name: still works
    [InlineData("", "nightly", BuildChannel.Nightly)]               // new name empty: the old one counts
    [InlineData("beta", "release", BuildChannel.Beta)]              // both set: the new name wins
    [InlineData("dev", "nightly", BuildChannel.Dev)]                // the new name wins even when it says "dev"
    [InlineData(null, null, BuildChannel.Dev)]
    public void The_former_channel_variable_still_works_and_the_new_name_wins(string? current, string? legacy, BuildChannel expected)
    {
        using var _ = new BaseDirFile("version.txt", "v2026.11.12\nv2026.11.12.13.557\n");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [LegacyNames.LegacyChannelVariable] = legacy,
            ["KLARIX_CHANNEL"] = current,
        }).Build();

        var svc = new VersionService(new StubHostEnvironment(), config, new CapturingLogger<VersionService>());

        Assert.Equal(expected, svc.Channel);
    }

    [Fact]
    public void An_unknown_channel_value_counts_as_a_dev_build_and_is_logged()
    {
        var log = new CapturingLogger<VersionService>();
        var svc = Create("stable", log: log);

        Assert.Equal(BuildChannel.Dev, svc.Channel);
        Assert.True(svc.IsDev);
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("stable"));
    }

    [Theory]
    [InlineData("release")]
    [InlineData("beta")]
    [InlineData("nightly")]
    public void The_Development_environment_always_means_a_dev_build(string channel)
    {
        Assert.Equal(BuildChannel.Dev, Create(channel, environment: "Development").Channel);
    }

    [Fact]
    public void Display_shows_five_segments_and_the_symbol_of_the_channel_a_release_has_none()
    {
        using var _ = new BaseDirFile("version.txt", "v2026.11.12\nv2026.11.12.13.557\n");

        Assert.Equal("v2026.11.12.13.557 (α)", Create("nightly").Display);
        Assert.Equal("v2026.11.12.13.557 (β)", Create("beta").Display);
        Assert.Equal("v2026.11.12.13.557", Create("release").Display);
        Assert.Equal("v2026.11.12.13.557 (</>)", Create().Display);
        Assert.Equal("α", Create("nightly").Symbol);
        Assert.Null(Create("release").Symbol);
    }

    [Fact]
    public void The_dev_marker_is_computed_at_run_time_and_never_part_of_the_version_data()
    {
        using var _ = new BaseDirFile("version.txt", "v2026.11.12\nv2026.11.12.13.557\n");
        var svc = Create();
        Assert.DoesNotContain("</>", svc.Release);
        Assert.DoesNotContain("</>", svc.Five);
        Assert.DoesNotContain("<", File.ReadAllText(Path.Combine(RepoPaths.Root, "version.txt")));
    }

    [Fact]
    public void EntryVersion_is_the_heading_form_of_the_channels_changelog()
    {
        using var _ = new BaseDirFile("version.txt", "v2026.11.12\nv2026.11.12.13.557\n");

        Assert.Equal("v2026.11.12", Create("release").EntryVersion);                 // releases carry three segments
        Assert.Equal("v2026.11.12.13.557", Create("beta").EntryVersion);              // beta and nightly five
        Assert.Equal("v2026.11.12.13.557", Create("nightly").EntryVersion);
        Assert.Equal("release", Create("release").ChannelName);
    }
}
