using Klarix.Desktop.Hosting;

namespace Klarix.Desktop.Tests;

/// <summary>Two copies of the program on one data folder: the real server's lock file refuses the second one, and the second one says why.</summary>
[Collection("Process state")]
public sealed class SecondCopyTests
{
    private static KlarixServerLauncher Launcher(string folder)
    {
        var paths = new DesktopPaths(folder);
        var host = new DesktopHostBridge(paths, InstallState.NotInstalled, new Autostart(new FileAutostartStore(paths.AutostartTestFile), () => null), developmentRun: false);
        return new KlarixServerLauncher(new ServerStartOptions(paths, new DesktopOptions(Dev: false, Smoke: true, Autostart: false), "dev", "nightly", host, new DpapiProtector()));
    }

    [Fact]
    public async Task The_second_copy_on_the_same_data_folder_is_refused_with_the_reason_and_the_first_keeps_running()
    {
        using var temp = new TempFolder();
        var folder = temp.File("data");
        DesktopLog.Init(temp.File("logs"));
        await using var first = await Launcher(folder).StartAsync(new Progress<StartStage>(), TestContext.Current.CancellationToken);

        var refused = await Assert.ThrowsAsync<HostException>(() => Launcher(folder).StartAsync(new Progress<StartStage>(), TestContext.Current.CancellationToken));

        Assert.Equal(HostErrorCode.ServerStartFailed, refused.ErrorCode);
        Assert.Contains("läuft schon", refused.Message);
        Assert.Contains(folder, refused.Message);
        Assert.Null(await Readiness.WaitForOkAsync(new Uri(first.BaseUri, "api/health"), TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        // Free again: nobody is named any more, and the next start works
        await first.StopAsync();
        Assert.Null(KlarixServerLauncher.UsedByAnotherCopy(folder));
        await using var next = await Launcher(folder).StartAsync(new Progress<StartStage>(), TestContext.Current.CancellationToken);
    }
}
