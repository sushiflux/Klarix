using System.Net;
using System.Security.Cryptography;
using Klarix.Api.Desktop;
using Klarix.Desktop.Hosting;
using Velopack;
using Velopack.Sources;
using static Klarix.Desktop.Tests.UpdateTestSupport;

namespace Klarix.Desktop.Tests;

/// <summary>
/// The installer against the real Velopack code (update manager, feed parsing, checksum check, version order) with only the network replaced
/// and the updater never started. The installation is a test locator in a temporary folder: nothing is installed, nothing is written to the
/// real profile (<c>%LOCALAPPDATA%\Klarix</c>, the Start menu), no window opens. The last step, Velopack's updater swapping the program, needs a
/// really installed copy and is not covered here.
/// </summary>
[Collection("Process state")]
public sealed class VelopackInstallerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "klarix-desktop-tests", Guid.NewGuid().ToString("N"));
    // A package id of its own per test: Velopack's update lock is named after it
    private readonly string _appId = "KlarixTest" + Guid.NewGuid().ToString("N")[..8];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Packages => Path.Combine(_root, "packages");

    private static string BaseUrl(string tag) => $"{Repository}/releases/download/{tag}/";

    private sealed record Applied(string Version, string FileName, bool Restart);

    private sealed class Recorder
    {
        public List<Applied> Calls { get; } = [];

        public void Apply(UpdateManager manager, VelopackAsset asset, bool restart) => Calls.Add(new Applied(asset.Version.ToString(), asset.FileName, restart));
    }

    private sealed class Progresses : IProgress<DesktopDownloadProgress>
    {
        private readonly List<DesktopDownloadProgress> _all = [];

        public IReadOnlyList<DesktopDownloadProgress> All
        {
            get { lock (_all) return [.. _all]; }
        }

        public void Report(DesktopDownloadProgress value)
        {
            lock (_all) _all.Add(value);
        }
    }

    /// <summary>One release of the fake network: its feed and its package under the base address of its tag.</summary>
    private FakeDownloader Release(string tag, string pack, string channel, byte[]? package = null, string? sha256 = null, string? appId = null, string? feedVersion = null)
    {
        package ??= Package();
        var name = PackageName(pack, channel);
        return new FakeDownloader(BaseUrl(tag), new Dictionary<string, byte[]>
        {
            [$"releases.{channel}.json"] = Feed(appId ?? _appId, feedVersion ?? pack, name, package, sha256),
            [name] = package,
        });
    }

    private VelopackInstaller Installer(IFileDownloader downloader, Recorder? recorder = null, string installed = InstalledNightly, Uri? testSource = null) =>
        new(Repository, testSource, Locator(_appId, installed, Packages), downloader, recorder is null ? null : recorder.Apply);

    private static DesktopUpdateTarget A => Target(TagA, PackA, "nightly");

    private static DesktopUpdateTarget B => Target(TagB, PackB, "nightly");

    // ---- download and verify ----

    [Fact]
    public async Task A_package_is_downloaded_from_the_feed_of_its_own_release_and_verified()
    {
        var net = Release(TagA, PackA, "nightly");
        var installer = Installer(net);
        var progress = new Progresses();

        await installer.PrepareAsync(A, progress, Ct);

        Assert.Equal($"{BaseUrl(TagA)}releases.nightly.json", net.Urls[0]);
        Assert.Contains(net.Urls, u => u == $"{BaseUrl(TagA)}{PackageName(PackA, "nightly")}");
        Assert.True(File.Exists(Path.Combine(Packages, PackageName(PackA, "nightly"))));
        Assert.True(installer.HasPrepared);
        // From 100 % on the checksum is checked: the state "verifying"
        Assert.Equal(new DesktopDownloadProgress(100, true), progress.All[^1]);
        Assert.Contains(progress.All, p => p == new DesktopDownloadProgress(40, false));
    }

    [Fact]
    public async Task A_nightly_installation_can_receive_a_release_package_from_the_release_feed()
    {
        // The package channel is the one of the offered release, not the one of the installation
        var net = Release(TagRelease, PackRelease, "release");
        var installer = Installer(net, installed: InstalledNightly);

        await installer.PrepareAsync(Target(TagRelease, PackRelease, "release"), new Progresses(), Ct);

        Assert.Contains(net.Urls, u => u.EndsWith($"/{TagRelease}/releases.release.json", StringComparison.Ordinal));
        Assert.True(installer.HasPrepared);
    }

    [Fact]
    public async Task A_corrupted_package_is_refused_as_a_checksum_failure_and_not_kept()
    {
        var wrong = Convert.ToHexString(SHA256.HashData("something else"u8));
        var installer = Installer(Release(TagA, PackA, "nightly", sha256: wrong));

        var error = await Assert.ThrowsAsync<DesktopUpdateException>(() => installer.PrepareAsync(A, new Progresses(), Ct));

        Assert.Equal(DesktopUpdateFailure.ChecksumFailed, error.Failure);
        Assert.False(File.Exists(Path.Combine(Packages, PackageName(PackA, "nightly"))));
        Assert.False(installer.HasPrepared);
    }

    [Fact]
    public async Task A_release_without_a_windows_package_says_so()
    {
        var installer = Installer(new FakeDownloader(BaseUrl(TagA), new Dictionary<string, byte[]>()));

        var error = await Assert.ThrowsAsync<DesktopUpdateException>(() => installer.PrepareAsync(A, new Progresses(), Ct));

        Assert.Equal(DesktopUpdateFailure.NoPackage, error.Failure);
    }

    [Fact]
    public async Task A_network_failure_is_a_download_failure()
    {
        var installer = Installer(new ThrowingDownloader());

        var error = await Assert.ThrowsAsync<DesktopUpdateException>(() => installer.PrepareAsync(A, new Progresses(), Ct));

        Assert.Equal(DesktopUpdateFailure.DownloadFailed, error.Failure);
        Assert.Contains("kein Netz", error.Message);
    }

    [Fact]
    public async Task Only_the_package_the_backend_asked_for_is_taken_from_a_feed()
    {
        // The feed of the release lists another version than the tag says: nothing is taken
        var wrongVersion = Release(TagA, PackA, "nightly", feedVersion: PackB);
        await Assert.ThrowsAsync<DesktopUpdateException>(() => Installer(wrongVersion).PrepareAsync(A, new Progresses(), Ct));

        // A feed of another program is not ours
        var foreign = Release(TagA, PackA, "nightly", appId: "SomethingElse");
        var error = await Assert.ThrowsAsync<DesktopUpdateException>(() => Installer(foreign).PrepareAsync(A, new Progresses(), Ct));
        Assert.Equal(DesktopUpdateFailure.NoPackage, error.Failure);
    }

    [Fact]
    public async Task A_file_name_with_a_path_in_the_feed_is_refused()
    {
        var package = Package();
        var net = new FakeDownloader(BaseUrl(TagA), new Dictionary<string, byte[]>
        {
            ["releases.nightly.json"] = Feed(_appId, PackA, "..\\evil.nupkg", package),
            ["..\\evil.nupkg"] = package,
        });
        var installer = Installer(net);

        var error = await Assert.ThrowsAsync<DesktopUpdateException>(() => installer.PrepareAsync(A, new Progresses(), Ct));

        Assert.Equal(DesktopUpdateFailure.DownloadFailed, error.Failure);
        Assert.Equal(0, net.FileDownloads);
    }

    // ---- never a downgrade ----

    [Theory]
    [InlineData("2026.12.14-alpha.0.123")] // the same version
    [InlineData("2026.12.14-alpha.0.200")] // a newer one is installed
    [InlineData("2027.1.1")]
    public async Task A_package_that_is_not_newer_than_the_installed_version_is_refused_before_anything_is_downloaded(string installed)
    {
        var net = Release(TagA, PackA, "nightly");
        var installer = Installer(net, installed: installed);

        var error = await Assert.ThrowsAsync<DesktopUpdateException>(() => installer.PrepareAsync(A, new Progresses(), Ct));

        Assert.Equal(DesktopUpdateFailure.DowngradeRefused, error.Failure);
        Assert.Empty(net.Urls);
        Assert.False(installer.HasPrepared);
    }

    [Theory]
    [InlineData("v2026.12.14.0.123", "2026.12.14-alpha.0.123", "nightly")]   // a tag shape that is no package
    [InlineData(TagA, "2026.12.14-alpha.0.999", "nightly")]                   // a version that is not the tag's
    [InlineData(TagA, PackA, "release")]                                      // a channel that is not the tag's
    [InlineData("latest", PackA, "nightly")]
    [InlineData("", PackA, "nightly")]
    public async Task A_target_that_does_not_belong_to_one_tag_never_reaches_the_network(string tag, string pack, string channel)
    {
        var net = Release(TagA, PackA, "nightly");
        var installer = Installer(net);

        await Assert.ThrowsAsync<ArgumentException>(() => installer.PrepareAsync(Target(tag, pack, channel), new Progresses(), Ct));

        Assert.Empty(net.Urls);
    }

    // ---- idempotent, cancellable, joinable ----

    [Fact]
    public async Task A_second_call_for_a_finished_download_does_not_download_again()
    {
        var net = Release(TagA, PackA, "nightly");
        var installer = Installer(net);
        await installer.PrepareAsync(A, new Progresses(), Ct);
        var requests = net.Urls.Count;
        var progress = new Progresses();

        await installer.PrepareAsync(A, progress, Ct);

        Assert.Equal(1, net.FileDownloads);
        Assert.Equal(requests, net.Urls.Count);
        Assert.Equal(new DesktopDownloadProgress(100, false), progress.All[^1]);
    }

    [Fact]
    public async Task After_a_restart_of_the_program_a_complete_package_in_the_folder_is_confirmed_without_a_download()
    {
        var first = Release(TagA, PackA, "nightly");
        await Installer(first).PrepareAsync(A, new Progresses(), Ct);
        Assert.Equal(1, first.FileDownloads);

        // The next run of the program knows nothing (a new installer object); the file is still in the package folder
        var again = Release(TagA, PackA, "nightly");
        var installer = Installer(again);
        await installer.PrepareAsync(A, new Progresses(), Ct);

        Assert.Equal(0, again.FileDownloads);
        Assert.True(installer.HasPrepared);
    }

    [Fact]
    public async Task A_damaged_package_in_the_folder_is_downloaded_again()
    {
        Directory.CreateDirectory(Packages);
        await File.WriteAllBytesAsync(Path.Combine(Packages, PackageName(PackA, "nightly")), "truncated"u8.ToArray(), Ct);
        var net = Release(TagA, PackA, "nightly");
        var installer = Installer(net);

        await installer.PrepareAsync(A, new Progresses(), Ct);

        Assert.Equal(1, net.FileDownloads);
        Assert.Equal(Package(), await File.ReadAllBytesAsync(Path.Combine(Packages, PackageName(PackA, "nightly")), Ct));
    }

    [Fact]
    public async Task A_second_call_while_the_download_runs_joins_it()
    {
        var gate = new TaskCompletionSource();
        var net = Release(TagA, PackA, "nightly");
        net.Gate = gate.Task;
        var installer = Installer(net);
        var first = new Progresses();
        var second = new Progresses();

        var one = installer.PrepareAsync(A, first, Ct);
        await WaitUntilAsync(() => first.All.Any(p => p.Percent == 40));
        var two = installer.PrepareAsync(A, second, Ct);
        // The latecomer starts where the download is
        Assert.Equal(new DesktopDownloadProgress(40, false), second.All[0]);
        gate.SetResult();
        await Task.WhenAll(one, two);

        Assert.Equal(1, net.FileDownloads);
        Assert.Equal(new DesktopDownloadProgress(100, true), first.All[^1]);
        Assert.Equal(new DesktopDownloadProgress(100, true), second.All[^1]);
    }

    [Fact]
    public async Task The_shared_download_goes_on_while_one_of_two_callers_cancels_and_stops_when_the_last_one_leaves()
    {
        var gate = new TaskCompletionSource();
        var net = Release(TagA, PackA, "nightly");
        net.Gate = gate.Task;
        var installer = Installer(net);
        using var leaving = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        using var staying = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var gone = installer.PrepareAsync(A, new Progresses(), leaving.Token);
        await WaitUntilAsync(() => net.FileDownloads == 1);
        var stays = installer.PrepareAsync(A, new Progresses(), staying.Token);
        await leaving.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gone);
        Assert.False(stays.IsCompleted);

        gate.SetResult();
        await stays;
        Assert.True(installer.HasPrepared);

        // Everybody leaves: the download is cancelled, nothing becomes prepared
        var otherGate = new TaskCompletionSource();
        var other = Release(TagB, PackB, "nightly");
        other.Gate = otherGate.Task;
        var second = Installer(other);
        using var only = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var task = second.PrepareAsync(B, new Progresses(), only.Token);
        await WaitUntilAsync(() => other.FileDownloads == 1);
        await only.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.False(second.HasPrepared);
    }

    [Fact]
    public async Task A_cancelled_newer_download_leaves_the_older_prepared_package_alone()
    {
        var recorder = new Recorder();
        var older = Release(TagA, PackA, "nightly");
        var gate = new TaskCompletionSource();
        var newer = Release(TagB, PackB, "nightly");
        newer.Gate = gate.Task;
        var installer = Installer(new CombinedDownloader(older, newer), recorder);
        await installer.PrepareAsync(A, new Progresses(), Ct);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var task = installer.PrepareAsync(B, new Progresses(), cts.Token);
        await WaitUntilAsync(() => newer.FileDownloads == 1);
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);

        Assert.True(installer.HasPrepared);
        Assert.True(installer.ApplyPrepared(restart: true));
        Assert.Equal(PackA, Assert.Single(recorder.Calls).Version);
        Assert.True(File.Exists(Path.Combine(Packages, PackageName(PackA, "nightly"))));
    }

    [Fact]
    public async Task A_failed_newer_download_leaves_the_older_prepared_package_alone()
    {
        var recorder = new Recorder();
        var older = Release(TagA, PackA, "nightly");
        var wrong = Convert.ToHexString(SHA256.HashData("something else"u8));
        var newer = Release(TagB, PackB, "nightly", sha256: wrong);
        var installer = Installer(new CombinedDownloader(older, newer), recorder);
        await installer.PrepareAsync(A, new Progresses(), Ct);

        var error = await Assert.ThrowsAsync<DesktopUpdateException>(() => installer.PrepareAsync(B, new Progresses(), Ct));

        Assert.Equal(DesktopUpdateFailure.ChecksumFailed, error.Failure);
        // Velopack empties its package folder when a checksum fails: the older package must have come back, and nothing stays parked
        Assert.True(File.Exists(Path.Combine(Packages, PackageName(PackA, "nightly"))));
        Assert.False(File.Exists(Path.Combine(Packages, PackageName(PackB, "nightly"))));
        Assert.False(Directory.Exists(Packages + ".keep") && Directory.GetFiles(Packages + ".keep").Length > 0);
        Assert.True(installer.ApplyPrepared(restart: false));
        Assert.Equal(PackA, Assert.Single(recorder.Calls).Version);
    }

    [Fact]
    public async Task A_newer_package_that_succeeded_replaces_the_older_one_as_the_one_that_is_applied()
    {
        var recorder = new Recorder();
        var installer = Installer(new CombinedDownloader(Release(TagA, PackA, "nightly"), Release(TagB, PackB, "nightly")), recorder);
        await installer.PrepareAsync(A, new Progresses(), Ct);
        await installer.PrepareAsync(B, new Progresses(), Ct);

        Assert.True(installer.ApplyPrepared(restart: true));

        Assert.Equal(new Applied(PackB, PackageName(PackB, "nightly"), true), Assert.Single(recorder.Calls));
    }

    [Fact]
    public async Task While_a_newer_package_downloads_the_older_one_can_still_be_applied_for_the_close()
    {
        // "Install on exit" with a newer download running: the window closes, the download is cancelled, and the older package must be applied
        var recorder = new Recorder();
        var gate = new TaskCompletionSource();
        var newer = Release(TagB, PackB, "nightly");
        newer.Gate = gate.Task;
        var installer = Installer(new CombinedDownloader(Release(TagA, PackA, "nightly"), newer), recorder);
        await installer.PrepareAsync(A, new Progresses(), Ct);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var download = installer.PrepareAsync(B, new Progresses(), cts.Token);
        await WaitUntilAsync(() => newer.FileDownloads == 1);

        Assert.True(installer.ApplyPrepared(restart: false));

        Assert.Equal(new Applied(PackA, PackageName(PackA, "nightly"), false), Assert.Single(recorder.Calls));
        Assert.True(File.Exists(Path.Combine(Packages, PackageName(PackA, "nightly"))));
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => download);
    }

    [Fact]
    public async Task A_package_left_parked_by_an_ended_run_is_dropped_at_the_next_download()
    {
        var parking = Packages + ".keep";
        Directory.CreateDirectory(parking);
        await File.WriteAllBytesAsync(Path.Combine(parking, "old.nupkg"), Package(), Ct);

        await Installer(Release(TagA, PackA, "nightly")).PrepareAsync(A, new Progresses(), Ct);

        Assert.False(Directory.Exists(parking));
    }

    // ---- apply ----

    [Fact]
    public async Task Applying_hands_the_prepared_package_to_the_updater_with_or_without_restart()
    {
        var recorder = new Recorder();
        var installer = Installer(Release(TagA, PackA, "nightly"), recorder);
        Assert.False(installer.ApplyPrepared(restart: true));
        Assert.Empty(recorder.Calls);

        await installer.PrepareAsync(A, new Progresses(), Ct);
        Assert.True(installer.ApplyPrepared(restart: true));
        Assert.True(installer.ApplyPrepared(restart: false));

        Assert.Equal([true, false], recorder.Calls.Select(c => c.Restart));
        Assert.All(recorder.Calls, c => Assert.Equal(PackA, c.Version));
    }

    [Fact]
    public async Task A_package_that_vanished_from_the_folder_is_not_applied()
    {
        var recorder = new Recorder();
        var installer = Installer(Release(TagA, PackA, "nightly"), recorder);
        await installer.PrepareAsync(A, new Progresses(), Ct);
        File.Delete(Path.Combine(Packages, PackageName(PackA, "nightly")));

        Assert.Throws<FileNotFoundException>(() => installer.ApplyPrepared(restart: true));
        Assert.Empty(recorder.Calls);
    }

    // ---- the test source ----

    [Fact]
    public void The_base_address_is_the_download_folder_of_the_release_or_the_tag_folder_of_the_test_source()
    {
        Assert.Equal($"{Repository}/releases/download/{TagA}/", TaggedReleaseSource.BaseUrl(Repository + "/", null, TagA));
        Assert.Equal($"http://127.0.0.1:5999/{TagA}/", TaggedReleaseSource.BaseUrl(Repository, new Uri("http://127.0.0.1:5999/"), TagA));
        using var temp = new TempFolder();
        var folder = new Uri(temp.Path + Path.DirectorySeparatorChar);
        Assert.Equal(new Uri(folder, TagA + "/").AbsoluteUri, TaggedReleaseSource.BaseUrl(Repository, folder, TagA));
    }

    [Fact]
    public async Task A_local_server_as_test_source_serves_the_feed_and_the_package_below_the_tag()
    {
        var package = Package();
        var name = PackageName(PackA, "nightly");
        using var server = new LoopbackServer(new Dictionary<string, byte[]>
        {
            [$"{TagA}/releases.nightly.json"] = Feed(_appId, PackA, name, package),
            [$"{TagA}/{name}"] = package,
        });
        var installer = new VelopackInstaller(Repository, server.Address, Locator(_appId, InstalledNightly, Packages));

        await installer.PrepareAsync(A, new Progresses(), Ct);

        Assert.Equal([$"/{TagA}/releases.nightly.json", $"/{TagA}/{name}"], server.Requests);
        Assert.True(installer.HasPrepared);
        Assert.Equal(package, await File.ReadAllBytesAsync(Path.Combine(Packages, name), Ct));
    }

    [Fact]
    public async Task A_local_folder_as_test_source_serves_the_feed_and_the_package_below_the_tag()
    {
        var package = Package();
        var name = PackageName(PackA, "nightly");
        var feed = Path.Combine(_root, "feed");
        Directory.CreateDirectory(Path.Combine(feed, TagA));
        await File.WriteAllBytesAsync(Path.Combine(feed, TagA, "releases.nightly.json"), Feed(_appId, PackA, name, package), Ct);
        await File.WriteAllBytesAsync(Path.Combine(feed, TagA, name), package, Ct);
        var source = UpdateFeed.Choose(feed, Directory.Exists).Source;
        var installer = new VelopackInstaller(Repository, source, Locator(_appId, InstalledNightly, Packages));
        var progress = new Progresses();

        await installer.PrepareAsync(A, progress, Ct);

        Assert.True(installer.HasPrepared);
        Assert.Equal(package, await File.ReadAllBytesAsync(Path.Combine(Packages, name), Ct));
        Assert.Equal(new DesktopDownloadProgress(100, true), progress.All[^1]);
    }

    [Fact]
    public async Task A_local_folder_without_the_release_answers_no_package_and_a_corrupted_package_fails_the_check()
    {
        var feed = Path.Combine(_root, "feed");
        Directory.CreateDirectory(feed);
        var source = UpdateFeed.Choose(feed, Directory.Exists).Source;
        var empty = new VelopackInstaller(Repository, source, Locator(_appId, InstalledNightly, Packages));
        Assert.Equal(DesktopUpdateFailure.NoPackage, (await Assert.ThrowsAsync<DesktopUpdateException>(() => empty.PrepareAsync(A, new Progresses(), Ct))).Failure);

        var package = Package();
        var name = PackageName(PackA, "nightly");
        Directory.CreateDirectory(Path.Combine(feed, TagA));
        await File.WriteAllBytesAsync(Path.Combine(feed, TagA, "releases.nightly.json"), Feed(_appId, PackA, name, package, Convert.ToHexString(SHA256.HashData("x"u8))), Ct);
        await File.WriteAllBytesAsync(Path.Combine(feed, TagA, name), package, Ct);
        var broken = new VelopackInstaller(Repository, source, Locator(_appId, InstalledNightly, Packages));
        Assert.Equal(DesktopUpdateFailure.ChecksumFailed, (await Assert.ThrowsAsync<DesktopUpdateException>(() => broken.PrepareAsync(A, new Progresses(), Ct))).Failure);
    }

    // ---- the bank proxy ----

    private sealed class RecordingProxy : IWebProxy
    {
        public int Asked;

        public ICredentials? Credentials { get; set; }

        public Uri? GetProxy(Uri destination)
        {
            Interlocked.Increment(ref Asked);
            return new Uri("http://127.0.0.1:9/");
        }

        public bool IsBypassed(Uri host)
        {
            Interlocked.Increment(ref Asked);
            return false;
        }
    }

    [Fact]
    public async Task The_download_does_not_go_through_the_process_wide_bank_proxy()
    {
        // The FinTS proxy of the backend replaces WebRequest.DefaultWebProxy and answers "go through me" for every address. The update
        // download uses an HttpClient, which must never ask it.
        var package = Package();
        var name = PackageName(PackA, "nightly");
        using var server = new LoopbackServer(new Dictionary<string, byte[]>
        {
            [$"{TagA}/releases.nightly.json"] = Feed(_appId, PackA, name, package),
            [$"{TagA}/{name}"] = package,
        });
        var trap = new RecordingProxy();
        var previous = WebRequest.DefaultWebProxy;
        WebRequest.DefaultWebProxy = trap;
        try
        {
            var installer = new VelopackInstaller(Repository, server.Address, Locator(_appId, InstalledNightly, Packages));
            await installer.PrepareAsync(A, new Progresses(), Ct);

            Assert.True(installer.HasPrepared);
            Assert.Equal(0, trap.Asked);
        }
        finally
        {
            WebRequest.DefaultWebProxy = previous;
        }
    }

    // ---- helpers ----

    private sealed class ThrowingDownloader : Velopack.Sources.IFileDownloader
    {
        public Task DownloadFile(string url, string targetFile, Action<int> progress, IDictionary<string, string>? headers = null, double timeout = 30, CancellationToken cancelToken = default) =>
            throw new HttpRequestException("kein Netz");

        public Task<byte[]> DownloadBytes(string url, IDictionary<string, string>? headers = null, double timeout = 30) => throw new HttpRequestException("kein Netz");

        public Task<string> DownloadString(string url, IDictionary<string, string>? headers = null, double timeout = 30) => throw new HttpRequestException("kein Netz");
    }

    /// <summary>Answers for several releases: each request goes to the fake network whose release it names.</summary>
    private sealed class CombinedDownloader(params FakeDownloader[] releases) : Velopack.Sources.IFileDownloader
    {
        public Task DownloadFile(string url, string targetFile, Action<int> progress, IDictionary<string, string>? headers = null, double timeout = 30, CancellationToken cancelToken = default) =>
            Pick(url).DownloadFile(url, targetFile, progress, headers, timeout, cancelToken);

        public Task<byte[]> DownloadBytes(string url, IDictionary<string, string>? headers = null, double timeout = 30) => Pick(url).DownloadBytes(url, headers, timeout);

        public Task<string> DownloadString(string url, IDictionary<string, string>? headers = null, double timeout = 30) => Pick(url).DownloadString(url, headers, timeout);

        private FakeDownloader Pick(string url) =>
            releases.First(r => url.StartsWith(r.Base, StringComparison.Ordinal));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > until) throw new TimeoutException("The condition did not become true in time.");
            await Task.Delay(10, Ct);
        }
    }

    public void Dispose()
    {
        // Velopack keeps its update lock file open until the update manager is finalized
        for (var attempt = 0; attempt < 3 && Directory.Exists(_root); attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            try { Directory.Delete(_root, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Sleep(50); }
        }
    }
}
