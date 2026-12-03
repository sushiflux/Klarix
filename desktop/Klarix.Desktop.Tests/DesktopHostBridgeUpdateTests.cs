using Klarix.Api.Desktop;
using Klarix.Api.Versioning;
using Klarix.Desktop.Hosting;
using static Klarix.Desktop.Tests.UpdateTestSupport;

namespace Klarix.Desktop.Tests;

/// <summary>What the backend asks of the host for updates, with a fake installer: who can update, what is refused, and that nothing installs by itself.</summary>
public sealed class DesktopHostBridgeUpdateTests : IDisposable
{
    private readonly TempFolder _temp = new();

    private sealed class FakeInstaller : IUpdateInstaller
    {
        public bool HasPrepared { get; set; }

        public List<(DesktopUpdateTarget Target, CancellationToken Ct)> Prepares { get; } = [];

        public List<bool> Applied { get; } = [];

        public Task PrepareAsync(DesktopUpdateTarget target, IProgress<DesktopDownloadProgress> progress, CancellationToken ct)
        {
            Prepares.Add((target, ct));
            progress.Report(new DesktopDownloadProgress(100, true));
            HasPrepared = true;
            return Task.CompletedTask;
        }

        public bool ApplyPrepared(bool restart)
        {
            Applied.Add(restart);
            return HasPrepared;
        }
    }

    private static readonly InstallState Installed = new(true, @"C:\Programs\Klarix\current\Klarix.exe", "2026.12.10-alpha.0.100");

    private DesktopHostBridge Bridge(InstallState install, FakeInstaller? installer, bool dev = false) =>
        new(new DesktopPaths(_temp.Path), install, new Autostart(new FileAutostartStore(_temp.File("auto.json")), () => null), dev, installer);

    // ---- who can update ----

    [Fact]
    public void Only_an_installed_copy_that_is_not_a_development_run_can_update_itself()
    {
        Assert.Equal(DesktopUpdateSupport.Supported, Bridge(Installed, new FakeInstaller()).UpdateSupport);
        Assert.Equal(DesktopUpdateSupport.NotInstalled, Bridge(InstallState.NotInstalled, null).UpdateSupport);
        // Installed but without an installer is as good as not installed
        Assert.Equal(DesktopUpdateSupport.NotInstalled, Bridge(Installed, null).UpdateSupport);
        Assert.Equal(DesktopUpdateSupport.Dev, Bridge(InstallState.NotInstalled, null, dev: true).UpdateSupport);
        Assert.Equal(DesktopUpdateSupport.Dev, Bridge(Installed, new FakeInstaller(), dev: true).UpdateSupport);
    }

    [Fact]
    public async Task A_copy_that_cannot_update_refuses_to_download_and_to_book_or_apply_anything()
    {
        var bridge = Bridge(InstallState.NotInstalled, null);

        await Assert.ThrowsAsync<DesktopUpdateException>(() => bridge.PrepareUpdateAsync(Target(TagA, PackA, "nightly"), new Progress<DesktopDownloadProgress>(), CancellationToken.None));
        Assert.Throws<InvalidOperationException>(bridge.CloseAndApplyUpdate);
        Assert.Throws<InvalidOperationException>(() => bridge.SetApplyUpdateOnExit(true));
        Assert.False(bridge.ApplyUpdateOnExit);
        Assert.False(bridge.ApplyPreparedUpdate(restart: true));
        // Taking a booking back is always fine
        bridge.SetApplyUpdateOnExit(false);
    }

    // ---- download ----

    [Fact]
    public async Task The_download_is_handed_to_the_installer_with_the_token_of_the_caller()
    {
        var installer = new FakeInstaller();
        var bridge = Bridge(Installed, installer);
        using var cts = new CancellationTokenSource();
        var reports = new List<DesktopDownloadProgress>();

        await bridge.PrepareUpdateAsync(Target(TagA, PackA, "nightly"), new SyncProgress(reports.Add), cts.Token);

        var (target, token) = Assert.Single(installer.Prepares);
        Assert.Equal(Target(TagA, PackA, "nightly"), target);
        Assert.Equal(cts.Token, token);
        Assert.Equal(new DesktopDownloadProgress(100, true), Assert.Single(reports));
    }

    private sealed class SyncProgress(Action<DesktopDownloadProgress> report) : IProgress<DesktopDownloadProgress>
    {
        public void Report(DesktopDownloadProgress value) => report(value);
    }

    // ---- restart ----

    [Fact]
    public void Closing_for_an_update_only_asks_the_window_and_returns_at_once_without_installing_anything()
    {
        var installer = new FakeInstaller { HasPrepared = true };
        var bridge = Bridge(Installed, installer);
        var requests = 0;
        bridge.CloseForUpdateRequested += () => requests++;

        bridge.CloseAndApplyUpdate();

        Assert.Equal(1, requests);
        // The updater starts only after the window stopped the server, never from the request
        Assert.Empty(installer.Applied);
    }

    [Fact]
    public void Closing_for_an_update_needs_a_prepared_package_and_a_window()
    {
        var installer = new FakeInstaller();
        var bridge = Bridge(Installed, installer);
        var requests = 0;
        bridge.CloseForUpdateRequested += () => requests++;

        // Nothing downloaded: the backend hears it as a failure, the window is left alone
        Assert.Throws<InvalidOperationException>(bridge.CloseAndApplyUpdate);
        Assert.Equal(0, requests);

        // A package, but nobody who could close
        installer.HasPrepared = true;
        var windowless = Bridge(Installed, installer);
        Assert.Throws<InvalidOperationException>(windowless.CloseAndApplyUpdate);
    }

    // ---- install on exit ----

    [Fact]
    public void Install_on_exit_can_only_be_booked_for_a_prepared_package_and_can_be_taken_back()
    {
        var installer = new FakeInstaller();
        var bridge = Bridge(Installed, installer);

        Assert.Throws<InvalidOperationException>(() => bridge.SetApplyUpdateOnExit(true));
        Assert.False(bridge.ApplyUpdateOnExit);

        installer.HasPrepared = true;
        bridge.SetApplyUpdateOnExit(true);
        Assert.True(bridge.ApplyUpdateOnExit);
        bridge.SetApplyUpdateOnExit(false);
        Assert.False(bridge.ApplyUpdateOnExit);
    }

    [Fact]
    public void A_booking_only_counts_while_a_package_is_prepared()
    {
        var installer = new FakeInstaller { HasPrepared = true };
        var bridge = Bridge(Installed, installer);
        bridge.SetApplyUpdateOnExit(true);

        installer.HasPrepared = false;

        Assert.False(bridge.ApplyUpdateOnExit);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Applying_passes_the_restart_wish_to_the_installer(bool restart)
    {
        var installer = new FakeInstaller { HasPrepared = true };
        var bridge = Bridge(Installed, installer);

        Assert.True(bridge.ApplyPreparedUpdate(restart));

        Assert.Equal([restart], installer.Applied);
    }

    // ---- the one version type ----

    [Fact]
    public void The_host_uses_the_version_type_of_the_backend_and_the_one_table_of_the_repository()
    {
        // Every row of tests/fixtures/desktop-pack-versions.json: the targets the backend builds from a tag are exactly what the installer accepts,
        // and every refused tag never becomes a target
        var table = Support.ReadJson(Support.RepositoryFile("desktop-pack-versions.json"));
        var valid = table.GetProperty("valid").EnumerateArray().ToList();
        Assert.NotEmpty(valid);
        foreach (var row in valid)
        {
            var tag = row.GetProperty("tag").GetString()!;
            Assert.True(PackVersion.TryFromTag(tag, out var pack));
            var target = new DesktopUpdateTarget(tag, row.GetProperty("packageChannel").GetString()!, row.GetProperty("packVersion").GetString()!);
            Assert.Equal(new DesktopUpdateTarget(pack.Tag, pack.PackageChannel, pack.Version), target);
            VelopackInstaller.CheckTarget(target);
        }
        foreach (var tag in table.GetProperty("refused").EnumerateArray().Select(e => e.GetString()!))
        {
            Assert.Throws<ArgumentException>(() => VelopackInstaller.CheckTarget(new DesktopUpdateTarget(tag, "release", "2026.12.20")));
        }
    }

    [Fact]
    public void The_repository_of_the_installer_is_the_one_of_the_backend()
    {
        Assert.Equal(ReleaseOffers.DefaultRepository, new Uri(Brand.RepositoryUrl).AbsolutePath.Trim('/'));
    }

    public void Dispose() => _temp.Dispose();
}
