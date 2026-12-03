using Klarix.Desktop.Ui;

namespace Klarix.Desktop.Tests;

public sealed class IconTests
{
    private static readonly int[] Sizes = [16, 20, 24, 32, 40, 48, 64, 256];

    [Fact]
    public void The_icon_file_has_exactly_the_eight_sizes_all_png()
    {
        var ico = File.ReadAllBytes(Support.RepositoryFile("klarix.ico"));
        Assert.Equal(Sizes, IcoFile.Sizes(ico));
        foreach (var entry in IcoFile.Entries(ico))
        {
            Assert.Equal(entry.Width, entry.Height);
            Assert.Equal(32, entry.BitCount);
            Assert.True(IcoFile.IsPng(ico, entry), $"{entry.Width} px entry is not PNG");
        }
    }

    [Fact]
    public void The_icon_in_the_program_is_the_file_of_the_repository() =>
        Assert.Equal(File.ReadAllBytes(Support.RepositoryFile("klarix.ico")), Chrome.IconBytes());

    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(24)]
    [InlineData(32)]
    [InlineData(36)]
    [InlineData(48)]
    [InlineData(256)]
    public void The_icon_renders_at_every_size_the_window_asks_for_and_is_not_blank(int size)
    {
        using var image = Chrome.ImageAt(size);
        Assert.Equal((size, size), (image.Width, image.Height));
        var visible = 0;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (image.GetPixel(x, y).A > 128) visible++;
            }
        }
        Assert.True(visible > size * size / 8, $"{visible} visible pixels at {size} px");
        using var icon = Chrome.IconAt(size);
        Assert.Equal(size, icon.Width);
    }

    [Fact]
    public void The_nearest_bigger_entry_is_picked_and_the_biggest_when_none_is()
    {
        var entries = IcoFile.Entries(File.ReadAllBytes(Support.RepositoryFile("klarix.ico")));
        Assert.Equal(16, IcoFile.Pick(entries, 16).Width);
        Assert.Equal(40, IcoFile.Pick(entries, 36).Width);
        Assert.Equal(64, IcoFile.Pick(entries, 49).Width);
        Assert.Equal(256, IcoFile.Pick(entries, 300).Width);
    }

    [Fact]
    public void Garbage_is_no_icon()
    {
        Assert.Throws<InvalidDataException>(() => IcoFile.Entries([1, 2, 3]));
        Assert.Throws<InvalidDataException>(() => IcoFile.Entries([0, 0, 1, 0, 1, 0, 0, 0]));
    }

    [Fact]
    public void Both_wordmarks_load_for_light_and_dark()
    {
        using var light = Chrome.Wordmark(dark: false);
        using var dark = Chrome.Wordmark(dark: true);
        Assert.True(light.Width > 0 && dark.Width > 0);
    }
}
