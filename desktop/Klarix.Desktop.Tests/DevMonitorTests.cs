using Klarix.Desktop.Ui;

namespace Klarix.Desktop.Tests;

public sealed class DevMonitorTests
{
    private static DevMonitor.ScreenInfo Screen(string name, bool primary, int width, int height, params string[] ids) =>
        new(name, ids, primary, new Rectangle(primary ? 0 : 1920, 0, width, height));

    private static readonly DevMonitor.ScreenInfo Main = Screen(@"\\.\DISPLAY1", true, 1920, 1040, "MONITOR\\MAIN\\x");
    private static readonly DevMonitor.ScreenInfo Wide = Screen(@"\\.\DISPLAY2", false, 2560, 1400, "MONITOR\\WIDE\\y");
    private static readonly DevMonitor.ScreenInfo Tall = Screen(@"\\.\DISPLAY3", false, 1080, 1860, "MONITOR\\TALL\\z");
    private static readonly DevMonitor.ScreenInfo Small = Screen(@"\\.\DISPLAY4", false, 1280, 700, "MONITOR\\SMALL\\w");

    [Fact]
    public void Auto_takes_the_largest_landscape_screen_that_is_not_the_primary()
    {
        var screens = new[] { Main, Small, Tall, Wide };
        Assert.Equal(3, DevMonitor.Choose(screens, "auto").Index);
        Assert.Equal(3, DevMonitor.Choose(screens, null).Index);
        Assert.Null(DevMonitor.Choose(screens, "auto").Note);
    }

    [Fact]
    public void Without_a_landscape_screen_the_largest_other_one_is_taken()
    {
        Assert.Equal(1, DevMonitor.Choose([Main, Tall], "auto").Index);
    }

    [Fact]
    public void A_named_monitor_is_found_by_hardware_id_or_device_name_in_any_case()
    {
        var screens = new[] { Main, Wide, Small };
        Assert.Equal(2, DevMonitor.Choose(screens, "small").Index);
        Assert.Equal(2, DevMonitor.Choose(screens, @"\\.\display4").Index);
        Assert.Equal(1, DevMonitor.Choose(screens, "DISPLAY2").Index);
        Assert.Null(DevMonitor.Choose(screens, "WIDE").Note);
    }

    [Fact]
    public void The_primary_screen_is_never_chosen_while_another_exists()
    {
        var byName = DevMonitor.Choose([Main, Wide], "MAIN");
        Assert.Equal(1, byName.Index);
        Assert.Contains("Hauptbildschirm", byName.Note);

        var unknown = DevMonitor.Choose([Main, Wide], "does-not-exist");
        Assert.Equal(1, unknown.Index);
        Assert.Contains("nicht gefunden", unknown.Note);
    }

    [Fact]
    public void With_only_the_primary_screen_it_is_the_fallback_and_says_so()
    {
        var choice = DevMonitor.Choose([Main], "auto");
        Assert.Equal(0, choice.Index);
        Assert.NotNull(choice.Note);
        Assert.False(DevMonitor.HasNonPrimary([Main]));
        Assert.True(DevMonitor.HasNonPrimary([Main, Small]));
        Assert.Equal(-1, DevMonitor.Choose([], "auto").Index);
    }

    [Theory]
    [InlineData("auto", "inactive", true)]
    [InlineData("auto", "INACTIVE", true)]
    [InlineData("auto", " inactive ", true)]
    [InlineData("auto", "active", false)]
    [InlineData("auto", "", false)]
    [InlineData("auto", null, false)]
    [InlineData("", "inactive", false)]
    [InlineData(null, "inactive", false)]
    public void The_test_window_mode_needs_both_variables(string? monitor, string? mode, bool expected) =>
        Assert.Equal(expected, DevMonitor.IsTestWindowInactive(monitor, mode));

    [Fact]
    public void The_test_window_style_never_activates_and_has_no_taskbar_button_unless_asked()
    {
        const int plain = 0x00000100; // WS_EX_WINDOWEDGE
        Assert.Equal(plain, DevMonitor.InactiveExStyle(plain, inactive: false));
        var quiet = DevMonitor.InactiveExStyle(plain | DevMonitor.AppWindowStyle, inactive: true);
        Assert.NotEqual(0, quiet & DevMonitor.NoActivateStyle);
        Assert.NotEqual(0, quiet & DevMonitor.ToolWindowStyle);
        Assert.Equal(0, quiet & DevMonitor.AppWindowStyle);
        Assert.NotEqual(0, quiet & plain);

        var withButton = DevMonitor.InactiveExStyle(plain, inactive: true, taskbarButton: true);
        Assert.NotEqual(0, withButton & DevMonitor.NoActivateStyle);
        Assert.NotEqual(0, withButton & DevMonitor.AppWindowStyle);
        Assert.Equal(0, withButton & DevMonitor.ToolWindowStyle);
    }
}
