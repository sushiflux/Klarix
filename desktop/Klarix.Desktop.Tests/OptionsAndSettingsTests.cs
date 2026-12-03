using System.Reflection;
using Klarix.Desktop.Hosting;
using Klarix.Desktop.Ui;

namespace Klarix.Desktop.Tests;

public sealed class OptionsAndSettingsTests
{
    [Fact]
    public void The_command_line_is_read_case_insensitively_and_unknown_arguments_are_ignored()
    {
        Assert.Equal(new DesktopOptions(false, false, false), DesktopOptions.Parse([], fromSourceTree: false));
        Assert.Equal(new DesktopOptions(false, true, false), DesktopOptions.Parse(["--SMOKE"], false));
        Assert.Equal(new DesktopOptions(false, false, true), DesktopOptions.Parse(["--autostart", "--veloapp-install", "1.2.3"], false));
    }

    [Fact]
    public void Dev_counts_only_from_a_source_tree_and_is_refused_otherwise()
    {
        Assert.Equal(new DesktopOptions(true, false, false, DevRefused: false), DesktopOptions.Parse(["--dev"], fromSourceTree: true));
        var installed = DesktopOptions.Parse(["--dev"], fromSourceTree: false);
        Assert.False(installed.Dev);
        Assert.True(installed.DevRefused);
        Assert.False(DesktopOptions.Parse([], false).DevRefused);
    }

    [Fact]
    public void The_dev_ports_are_the_ones_of_the_vite_config()
    {
        Assert.Equal(5321, DesktopOptions.DevServerPort);
        Assert.Equal(5320, DesktopOptions.DevVitePort);
    }

    [Fact]
    public void Program_settings_round_trip_and_keep_only_valid_values()
    {
        using var temp = new TempFolder();
        var file = temp.File(ProgramSettings.FileName);
        Assert.Equal(new ProgramSettings(), ProgramSettings.Load(file));

        new ProgramSettings("dark", "en", "release").Save(file);
        Assert.Equal(new ProgramSettings("dark", "en", "release"), ProgramSettings.Load(file));

        File.WriteAllText(file, """{"theme":"blue","language":"fr","installationChannel":"beta"}""");
        Assert.Equal(new ProgramSettings(), ProgramSettings.Load(file));

        File.WriteAllText(file, "{ not json");
        Assert.Equal(new ProgramSettings(), ProgramSettings.Load(file));
    }

    [Theory]
    [InlineData("release", "release")]
    [InlineData("nightly", "nightly")]
    [InlineData("dev", "nightly")]
    [InlineData("", "nightly")]
    public void The_installation_channel_follows_the_build_and_is_then_kept(string build, string expected)
    {
        Assert.Equal(expected, ProgramSettings.InstallationChannelFor(build));
        Assert.Equal(expected, new ProgramSettings().WithInstallationChannel(build).InstallationChannel);
        Assert.Equal("nightly", new ProgramSettings(InstallationChannel: "nightly").WithInstallationChannel("release").InstallationChannel);
        Assert.Equal("release", new ProgramSettings(InstallationChannel: "release").WithInstallationChannel("nightly").InstallationChannel);
    }

    [Theory]
    [InlineData("nightly", "nightly")]
    [InlineData("RELEASE", "release")]
    [InlineData(" release ", "release")]
    [InlineData("", "dev")]
    [InlineData(null, "dev")]
    [InlineData("beta", "dev")]
    public void The_build_channel_comes_from_the_metadata_and_never_becomes_a_release_by_accident(string? text, string expected) =>
        Assert.Equal(expected, DesktopVersion.ParseChannel(text));

    [Fact]
    public void A_test_assembly_without_the_metadata_is_a_developer_build() =>
        Assert.Equal("dev", DesktopVersion.ChannelOf(Assembly.GetExecutingAssembly()));

    [Fact]
    public void A_development_run_is_always_the_dev_channel() =>
        Assert.Equal("dev", DesktopVersion.Channel(new DesktopOptions(true, false, false)));

    [Fact]
    public void The_readable_version_is_read_from_the_version_file_next_to_the_program()
    {
        using var temp = new TempFolder();
        File.WriteAllText(temp.File("version.txt"), "v2026.12.20\nv2026.12.14.3.456\n");
        Assert.Equal("v2026.12.20", DesktopVersion.Readable("release", temp.Path));
        Assert.StartsWith("v2026.12.14.3.456", DesktopVersion.Readable("nightly", temp.Path));
        Assert.NotEqual("v2026.12.20", DesktopVersion.Readable("nightly", temp.Path));
    }

    [Fact]
    public void A_system_close_is_bounded_and_a_normal_close_is_not()
    {
        Assert.Null(ClosePolicy.BoundedWait(CloseReason.UserClosing));
        Assert.Null(ClosePolicy.BoundedWait(CloseReason.ApplicationExitCall));
        Assert.Equal(TimeSpan.FromSeconds(5), ClosePolicy.BoundedWait(CloseReason.WindowsShutDown));
        Assert.Equal(TimeSpan.FromSeconds(5), ClosePolicy.BoundedWait(CloseReason.TaskManagerClosing));
    }
}
