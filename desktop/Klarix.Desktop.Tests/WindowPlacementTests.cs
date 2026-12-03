using Klarix.Desktop.Ui;

namespace Klarix.Desktop.Tests;

/// <summary>Contract 3.7: sizes and where the window opens.</summary>
public sealed class WindowPlacementTests
{
    private static readonly Rectangle Primary = new(0, 0, 1920, 1040);
    private static readonly Rectangle Second = new(1920, 0, 2560, 1400);
    private static readonly Size Default = new(1294, 840);

    [Fact]
    public void Sizes_follow_the_contract()
    {
        Assert.Equal(new Size(500, 500), WindowPlacement.MinimumClient);
        Assert.Equal(new Size(1280, 800), WindowPlacement.DefaultClient);
    }

    [Fact]
    public void A_first_start_is_centred_on_the_primary_working_area()
    {
        var (bounds, maximized) = WindowPlacement.Resolve(null, [Primary], Primary, Default);
        Assert.False(maximized);
        Assert.Equal(new Rectangle(313, 100, 1294, 840), bounds);
    }

    [Fact]
    public void A_small_screen_shrinks_the_default()
    {
        var small = new Rectangle(0, 0, 1024, 728);
        var (bounds, _) = WindowPlacement.Resolve(null, [small], small, Default);
        Assert.Equal(new Rectangle(0, 0, 1024, 728), bounds);
    }

    [Fact]
    public void Stored_bounds_on_a_connected_screen_are_used()
    {
        var stored = new StoredWindow(2100, 100, 1200, 800, Maximized: true);
        var (bounds, maximized) = WindowPlacement.Resolve(stored, [Primary, Second], Primary, Default);
        Assert.Equal(new Rectangle(2100, 100, 1200, 800), bounds);
        Assert.True(maximized);
    }

    [Fact]
    public void A_screen_that_is_gone_brings_the_window_back_to_the_primary_one()
    {
        var stored = new StoredWindow(2100, 100, 1200, 800, Maximized: true);
        var (bounds, maximized) = WindowPlacement.Resolve(stored, [Primary], Primary, Default);
        Assert.Equal(new Rectangle(313, 100, 1294, 840), bounds);
        Assert.False(maximized);
    }

    [Theory]
    [InlineData(-1190, 100)] // only 10 px of the top edge on the screen: cannot be grabbed
    [InlineData(500, -400)] // the top edge is above the screen
    [InlineData(500, 1030)] // only 10 px of height reachable
    public void An_unreachable_top_edge_is_not_restored(int x, int y)
    {
        var stored = new StoredWindow(x, y, 1200, 800, Maximized: false);
        var (bounds, _) = WindowPlacement.Resolve(stored, [Primary], Primary, Default);
        Assert.Equal(new Rectangle(313, 100, 1294, 840), bounds);
    }

    [Fact]
    public void A_top_edge_with_enough_on_screen_is_kept_even_when_the_rest_hangs_out()
    {
        var stored = new StoredWindow(-1000, 100, 1200, 800, Maximized: false);
        var (bounds, _) = WindowPlacement.Resolve(stored, [Primary], Primary, Default);
        Assert.Equal(new Rectangle(-1000, 100, 1200, 800), bounds);
    }

    [Theory]
    [InlineData(0, 800)]
    [InlineData(1200, 0)]
    [InlineData(-5, -5)]
    public void Unusable_sizes_fall_back_to_the_default(int width, int height)
    {
        var (bounds, _) = WindowPlacement.Resolve(new StoredWindow(100, 100, width, height, false), [Primary], Primary, Default);
        Assert.Equal(new Rectangle(313, 100, 1294, 840), bounds);
    }

    [Fact]
    public void The_stored_file_round_trips_and_a_damaged_one_is_ignored()
    {
        using var temp = new TempFolder();
        var file = temp.File("window.json");
        new StoredWindow(10, 20, 1000, 700, true).Save(file);
        Assert.Equal(new StoredWindow(10, 20, 1000, 700, true), StoredWindow.Load(file));
        File.WriteAllText(file, "{ not json");
        Assert.Null(StoredWindow.Load(file));
        Assert.Null(StoredWindow.Load(temp.File("missing.json")));
    }
}
