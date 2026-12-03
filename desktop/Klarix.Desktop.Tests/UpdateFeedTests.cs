using Klarix.Api.Desktop;
using Klarix.Desktop.Hosting;

namespace Klarix.Desktop.Tests;

/// <summary>The test source for updates (KLARIX_UPDATE_FEED): only a loopback server or an absolute local folder, anything else is ignored.</summary>
public sealed class UpdateFeedTests
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "klarix-feed-test");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Nothing_set_means_GitHub_without_a_message(string? value)
    {
        var choice = UpdateFeed.Choose(value, _ => true);

        Assert.Null(choice.Source);
        Assert.Null(choice.Ignored);
        Assert.Null(UpdateFeed.LogLine(choice));
    }

    [Theory]
    [InlineData("http://127.0.0.1:5999/", "http://127.0.0.1:5999/")]
    [InlineData("http://127.0.0.1:5999", "http://127.0.0.1:5999/")]
    [InlineData("  http://127.0.0.1:1/ ", "http://127.0.0.1:1/")]
    public void A_loopback_server_with_a_port_is_accepted(string value, string expected)
    {
        var choice = UpdateFeed.Choose(value, _ => false);

        Assert.Equal(expected, choice.Source?.AbsoluteUri);
        Assert.Null(choice.Ignored);
        Assert.True(DesktopConfiguration.IsAllowedTestSource(choice.Source!));
    }

    [Theory]
    [InlineData("https://127.0.0.1:5999/")]
    [InlineData("http://localhost:5999/")]
    [InlineData("http://127.0.0.1/")]
    [InlineData("http://127.0.0.1:0/")]
    [InlineData("http://127.0.0.1:65536/")]
    [InlineData("http://127.0.0.1:5999/path")]
    [InlineData("http://user@127.0.0.1:5999/")]
    [InlineData("http://192.168.1.5:5999/")]
    [InlineData("http://example.com/feed/")]
    [InlineData("https://github.com/sushiflux/Klarix")]
    [InlineData("file:///C:/feed/")]
    [InlineData("ftp://127.0.0.1/")]
    public void Any_other_address_is_ignored_and_says_why(string value)
    {
        var choice = UpdateFeed.Choose(value, _ => true);

        Assert.Null(choice.Source);
        Assert.False(string.IsNullOrEmpty(choice.Ignored));
        Assert.Contains("GitHub", UpdateFeed.LogLine(choice));
    }

    [Fact]
    public void An_absolute_existing_folder_is_accepted_as_a_file_address()
    {
        var choice = UpdateFeed.Choose(Folder, path => path == Folder);

        Assert.NotNull(choice.Source);
        Assert.True(choice.Source!.IsFile);
        Assert.Equal(Folder + Path.DirectorySeparatorChar, choice.Source.LocalPath);
        Assert.True(DesktopConfiguration.IsAllowedTestSource(choice.Source));
    }

    [Fact]
    public void A_dotted_path_is_resolved_before_the_folder_is_looked_at()
    {
        var choice = UpdateFeed.Choose(Path.Combine(Folder, "a", "..", "b"), path => path == Path.Combine(Folder, "b"));

        Assert.Equal(Path.Combine(Folder, "b") + Path.DirectorySeparatorChar, choice.Source?.LocalPath);
    }

    [Theory]
    [InlineData(@"\\server\share\feed")]
    [InlineData("//server/share/feed")]
    [InlineData(@"\/server\share")]
    [InlineData(@"/\server\share")]
    [InlineData(@"\\?\C:\feed")]
    [InlineData(@"\\?\UNC\server\share")]
    [InlineData(@"\??\UNC\server\share")]
    [InlineData(@"\??\C:\feed")]
    public void Network_and_device_paths_are_refused_without_looking_at_the_folder(string value)
    {
        var looked = false;
        var choice = UpdateFeed.Choose(value, _ => looked = true);

        Assert.Null(choice.Source);
        Assert.Contains("Netzwerkpfade", choice.Ignored);
        Assert.False(looked);
    }

    [Theory]
    [InlineData("feed")]
    [InlineData(@"..\feed")]
    [InlineData(@".\feed")]
    [InlineData("feed/sub")]
    public void A_relative_path_is_refused(string value)
    {
        var choice = UpdateFeed.Choose(value, _ => true);

        Assert.Null(choice.Source);
        Assert.Equal("der Pfad ist nicht absolut", choice.Ignored);
    }

    [Fact]
    public void A_folder_that_does_not_exist_is_ignored()
    {
        var choice = UpdateFeed.Choose(Folder, _ => false);

        Assert.Null(choice.Source);
        Assert.Equal("der Ordner existiert nicht", choice.Ignored);
    }

    [Fact]
    public void The_log_line_names_the_source_in_use()
    {
        var line = UpdateFeed.LogLine(UpdateFeed.Choose("http://127.0.0.1:5999/", _ => false));

        Assert.Contains("KLARIX_UPDATE_FEED", line);
        Assert.Contains("http://127.0.0.1:5999/", line);
    }
}
