using System.Net;
using System.Net.Sockets;
using Klarix.Desktop.Hosting;

namespace Klarix.Desktop.Tests;

/// <summary>Contract 3.6: a stable port per data folder.</summary>
public sealed class DesktopPortTests
{
    [Fact]
    public void The_first_start_takes_a_free_port_and_remembers_it()
    {
        using var temp = new TempFolder();
        var choice = DesktopPort.Choose(temp.Path, isFree: _ => true, freePort: () => 40123);
        Assert.Equal(new DesktopPort.Choice(40123, null), choice);

        var line = DesktopPort.Remember(temp.Path, 40123, choice.Stored);
        Assert.NotNull(line);
        Assert.False(line!.Value.Warning);
        Assert.Equal(40123, DesktopPort.Read(temp.Path));
    }

    [Fact]
    public void Later_starts_reuse_the_port_when_it_is_free()
    {
        using var temp = new TempFolder();
        DesktopPort.Remember(temp.Path, 40123, null);
        var choice = DesktopPort.Choose(temp.Path, isFree: port => port == 40123, freePort: () => 50000);
        Assert.Equal(new DesktopPort.Choice(40123, 40123), choice);
        Assert.Null(DesktopPort.Remember(temp.Path, 40123, choice.Stored));
    }

    [Fact]
    public void A_taken_port_gives_a_new_one_and_a_warning_about_the_lost_browser_storage()
    {
        using var temp = new TempFolder();
        DesktopPort.Remember(temp.Path, 40123, null);
        var choice = DesktopPort.Choose(temp.Path, isFree: _ => false, freePort: () => 50000);
        Assert.Equal(new DesktopPort.Choice(50000, 40123), choice);

        var line = DesktopPort.Remember(temp.Path, 50000, choice.Stored);
        Assert.True(line!.Value.Warning);
        Assert.Contains("40123", line.Value.Line);
        Assert.Contains("50000", line.Value.Line);
        Assert.Equal(50000, DesktopPort.Read(temp.Path));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{"port":80}""")]
    [InlineData("""{"port":70000}""")]
    [InlineData("""{"port":"abc"}""")]
    [InlineData("""{}""")]
    [InlineData("")]
    public void A_damaged_or_senseless_file_counts_as_none(string content)
    {
        using var temp = new TempFolder();
        File.WriteAllText(DesktopPort.FilePath(temp.Path), content);
        Assert.Null(DesktopPort.Read(temp.Path));
        Assert.Equal(55555, DesktopPort.Choose(temp.Path, isFree: _ => true, freePort: () => 55555).Port);
    }

    [Fact]
    public void Another_data_folder_has_its_own_port()
    {
        using var one = new TempFolder();
        using var two = new TempFolder();
        DesktopPort.Remember(one.Path, 40123, null);
        Assert.Null(DesktopPort.Read(two.Path));
        Assert.NotEqual(DesktopPort.FilePath(one.Path), DesktopPort.FilePath(two.Path));
    }

    [Fact]
    public void The_real_probe_sees_a_taken_port_and_a_free_one()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var taken = ((IPEndPoint)listener.LocalEndpoint).Port;
            Assert.False(DesktopPort.IsFree(taken));
        }
        finally
        {
            listener.Stop();
        }
        var free = DesktopPort.FreeLoopbackPort();
        Assert.InRange(free, 1024, 65535);
        Assert.True(DesktopPort.IsFree(free));
    }

    [Fact]
    public void An_unwritable_file_is_no_reason_to_fail()
    {
        using var temp = new TempFolder();
        // A folder where the file should be: the write fails, the program runs on
        Directory.CreateDirectory(DesktopPort.FilePath(temp.Path));
        var line = DesktopPort.Remember(temp.Path, 40123, null);
        Assert.True(line!.Value.Warning);
    }
}
