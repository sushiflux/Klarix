using System.Net;
using System.Text;
using Klarix.Api.Desktop;
using Klarix.Api.Versioning;
using Velopack;
using Velopack.Exceptions;
using Velopack.Locators;
using Velopack.Logging;
using Velopack.Sources;

namespace Klarix.Desktop.Hosting;

/// <summary>What the host does with the update packages (the seam between <see cref="DesktopHostBridge"/> and Velopack; faked in tests).</summary>
internal interface IUpdateInstaller
{
    /// <summary>A package was downloaded and verified and can be applied.</summary>
    bool HasPrepared { get; }

    /// <summary>
    /// Downloads and verifies exactly the package of <paramref name="target"/>. Cancellable. Idempotent: a call for a package that is being
    /// downloaded joins that download, a call for one that is already prepared returns without downloading again. A failed or cancelled
    /// attempt never discards the package that was prepared before.
    /// </summary>
    Task PrepareAsync(DesktopUpdateTarget target, IProgress<DesktopDownloadProgress> progress, CancellationToken ct);

    /// <summary>
    /// Starts Velopack's updater for the prepared package; it waits for this process to end, replaces the program and, with
    /// <paramref name="restart"/>, starts it again. False when nothing is prepared. Throws when the updater cannot be started.
    /// </summary>
    bool ApplyPrepared(bool restart);
}

/// <summary>
/// Moves the update packages with Velopack. The backend decides which release is offered (channel, order, never a downgrade); this class only
/// moves that one release: every GitHub release carries its own package feed (<c>releases.&lt;channel&gt;.json</c>) next to its package, so
/// <see cref="TaggedReleaseSource"/> reads just that feed. Velopack's own GitHub source looks at the newest releases of one channel and would
/// never offer a release to a nightly user. Downgrades are refused three times: by the backend, by the package order checked here before
/// anything is downloaded, and by <see cref="UpdateOptions.AllowVersionDowngrade"/> = false.
/// <para>
/// A test source (<c>KLARIX_UPDATE_FEED</c>, see <see cref="UpdateFeed"/>) replaces GitHub with a local server or folder that has the same
/// layout: <c>&lt;source&gt;/&lt;tag&gt;/releases.&lt;channel&gt;.json</c> and the package next to it.
/// </para>
/// <para>
/// The downloads use Velopack's <see cref="HttpClientFileDownloader"/>, an <see cref="HttpClient"/>. The process-wide FinTS proxy only replaces
/// <c>WebRequest.DefaultWebProxy</c>, which an HttpClient never reads (a test proves it), so an update never travels through the bank proxy.
/// </para>
/// </summary>
internal sealed class VelopackInstaller : IUpdateInstaller
{
    private readonly string _repositoryUrl;
    private readonly Uri? _testSource;
    private readonly IVelopackLocator? _locator;
    private readonly IFileDownloader? _downloader;
    private readonly Action<UpdateManager, VelopackAsset, bool> _apply;
    private readonly object _gate = new();
    private Run? _run;
    private Prepared? _prepared;

    /// <param name="repositoryUrl">The public repository, e.g. <see cref="Brand.RepositoryUrl"/>.</param>
    /// <param name="testSource">A test source already accepted by <see cref="UpdateFeed"/>, or null for GitHub.</param>
    /// <param name="locator">Null = the real installation. Tests pass a fake one that lives in a temporary folder.</param>
    /// <param name="downloader">Null = Velopack's HTTP downloader. Tests pass a fake.</param>
    /// <param name="apply">Null = start Velopack's updater. Tests pass a recorder so no process is started.</param>
    public VelopackInstaller(string repositoryUrl, Uri? testSource = null, IVelopackLocator? locator = null, IFileDownloader? downloader = null,
        Action<UpdateManager, VelopackAsset, bool>? apply = null)
    {
        _repositoryUrl = repositoryUrl.TrimEnd('/');
        _testSource = testSource;
        _locator = locator;
        _downloader = downloader;
        _apply = apply ?? StartUpdater;
    }

    public bool HasPrepared
    {
        get { lock (_gate) return _prepared is not null; }
    }

    // ---- prepare ----

    public async Task PrepareAsync(DesktopUpdateTarget target, IProgress<DesktopDownloadProgress> progress, CancellationToken ct)
    {
        // The target is checked before anything starts, so a malformed one never reaches the network
        CheckTarget(target);
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            Run? run = null;
            Run? blocking = null;
            lock (_gate)
            {
                if (_run is null) run = _run = StartRun(target);
                else if (_run.Target == target && !_run.Cancelling) run = _run;
                else blocking = _run;
                run?.Join(progress);
            }

            if (run is null)
            {
                // Another package is being downloaded (or the same one is being abandoned): one download at a time, then our turn
                try { await blocking!.Task.WaitAsync(ct).ConfigureAwait(false); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception) { /* its failure is its caller's business */ }
                continue;
            }

            // The shared download stops when its last waiter has gone
            using var leave = ct.Register(run.Leave);
            await run.Task.WaitAsync(ct).ConfigureAwait(false);
            return;
        }
    }

    private Run StartRun(DesktopUpdateTarget target)
    {
        var run = new Run(target);
        run.Task = Task.Run(async () =>
        {
            try
            {
                await RunAsync(target, run.Report, run.Token).ConfigureAwait(false);
            }
            finally
            {
                lock (_gate)
                {
                    if (ReferenceEquals(_run, run)) _run = null;
                }
            }
        });
        return run;
    }

    private async Task RunAsync(DesktopUpdateTarget target, Action<DesktopDownloadProgress> report, CancellationToken ct)
    {
        try
        {
            DropStaleParking();
            // Done before in this run: nothing to download, only a check that the file is still the verified one
            if (Reusable(target) is { } known && await StillValidAsync(known.Asset).ConfigureAwait(false))
            {
                DesktopLog.Info($"Das Update {target.Tag} ist schon geladen und geprüft, es wird nicht noch einmal geladen.");
                report(new DesktopDownloadProgress(100, false));
                return;
            }

            var manager = new UpdateManager(CreateSource(target), new UpdateOptions { ExplicitChannel = target.PackageChannel, AllowVersionDowngrade = false }, _locator);
            if (!manager.IsInstalled) throw new DesktopUpdateException(DesktopUpdateFailure.DownloadFailed, "Diese Kopie wurde nicht mit dem Setup installiert.");

            // Second line against a downgrade: the package order (SemVer 2) against what Velopack reports as installed
            if (!PackVersion.IsNewer(target.PackVersion, manager.CurrentVersion?.ToString()))
                throw new DesktopUpdateException(DesktopUpdateFailure.DowngradeRefused, $"Das Paket {target.PackVersion} ist nicht neuer als die installierte Version {manager.CurrentVersion}.");

            var update = await manager.CheckForUpdatesAsync().WaitAsync(ct).ConfigureAwait(false)
                ?? throw new DesktopUpdateException(DesktopUpdateFailure.NoPackage, $"Die Veröffentlichung {target.Tag} enthält kein Paket {target.PackVersion} für den Kanal {target.PackageChannel}.");
            // Third line: Velopack's own flag
            if (update.IsDowngrade) throw new DesktopUpdateException(DesktopUpdateFailure.DowngradeRefused, "Die Installation dieses Pakets wäre ein Rückschritt und wurde abgelehnt.");
            var asset = update.TargetFullRelease;

            if (await ExistingPackageValidAsync(asset).ConfigureAwait(false))
            {
                // Left by an earlier run of the program (the backend forgot it at the restart, the file did not): confirmed without a download
                DesktopLog.Info($"Das Paket {asset.FileName} liegt schon vollständig und geprüft im Paketordner, es wird nicht noch einmal geladen.");
                report(new DesktopDownloadProgress(100, false));
            }
            else
            {
                // Velopack empties its whole package folder when a checksum fails, which would take the older, still ready package with it:
                // that one waits in a folder of its own while the new one downloads and comes back if this attempt does not succeed
                ParkPrevious(target);
                var succeeded = false;
                try
                {
                    // Velopack verifies the checksum itself when the last byte is in: from 100 % on that is the "verifying" state
                    await manager.DownloadUpdatesAsync(update, percent => report(new DesktopDownloadProgress(Math.Clamp(percent, 0, 100), percent >= 100)), ct).ConfigureAwait(false);
                    // Only now the new package becomes the one that is applied: a failed or cancelled attempt leaves the old one alone
                    lock (_gate) _prepared = new Prepared(target, manager, asset);
                    succeeded = true;
                }
                finally
                {
                    FinishParking(succeeded);
                }
                return;
            }

            lock (_gate) _prepared = new Prepared(target, manager, asset);
        }
        catch (DesktopUpdateException)
        {
            throw;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (ChecksumFailedException ex)
        {
            throw new DesktopUpdateException(DesktopUpdateFailure.ChecksumFailed, "Das geladene Paket stimmt nicht mit seiner Prüfsumme überein und wurde verworfen.", ex);
        }
        catch (NotInstalledException ex)
        {
            throw new DesktopUpdateException(DesktopUpdateFailure.DownloadFailed, "Diese Kopie wurde nicht mit dem Setup installiert.", ex);
        }
        catch (AcquireLockFailedException ex)
        {
            throw new DesktopUpdateException(DesktopUpdateFailure.DownloadFailed, "Ein anderes Update dieses Programms läuft gerade.", ex);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            throw new DesktopUpdateException(DesktopUpdateFailure.NoPackage, $"Die Veröffentlichung {target.Tag} hat kein Paket für das Windows-Programm.", ex);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new DesktopUpdateException(DesktopUpdateFailure.DownloadFailed, $"Das Update konnte nicht geladen werden: {ex.Message}", ex);
        }
    }

    /// <summary>The package prepared earlier in this run, when it is the one asked for.</summary>
    private Prepared? Reusable(DesktopUpdateTarget target)
    {
        lock (_gate) return _prepared is { } p && p.Target == target ? p : null;
    }

    private async Task<bool> StillValidAsync(VelopackAsset asset)
    {
        try
        {
            return await PackageFile.IsValidAsync(PackagePath(asset), asset).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }

    /// <summary>A package file of this exact version that is already in the package folder and passes the checksum of the feed; a damaged one is removed so the download replaces it.</summary>
    private async Task<bool> ExistingPackageValidAsync(VelopackAsset asset)
    {
        var path = PackagePath(asset);
        if (!File.Exists(path)) return false;
        try
        {
            if (await PackageFile.IsValidAsync(path, asset).ConfigureAwait(false)) return true;
            DesktopLog.Warn($"Das vorhandene Paket {asset.FileName} besteht die Prüfung nicht und wird neu geladen.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DesktopLog.Warn($"Das vorhandene Paket {asset.FileName} konnte nicht geprüft werden und wird neu geladen: {ex.Message}");
        }
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the download overwrites it */ }
        return false;
    }

    // ---- the older package while a newer one downloads ----

    private (string Original, string Parked)? _parked;

    /// <summary>The folder where the ready package waits during a download of another one (next to Velopack's package folder, never inside it).</summary>
    private string ParkingFolder => Path.TrimEndingDirectorySeparator(Locator.PackagesDir ?? throw new InvalidOperationException("Der Paketordner der Installation ist unbekannt.")) + ".keep";

    /// <summary>A package parked by a run of the program that was ended in the middle of a download is of no use to anyone: nothing is prepared in a new run.</summary>
    private void DropStaleParking()
    {
        lock (_gate)
        {
            if (_prepared is not null || _parked is not null || !Directory.Exists(ParkingFolder)) return;
            try { Directory.Delete(ParkingFolder, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { DesktopLog.Warn($"Der Ordner {ParkingFolder} konnte nicht geleert werden: {ex.Message}"); }
        }
    }

    private void ParkPrevious(DesktopUpdateTarget target)
    {
        lock (_gate)
        {
            if (_prepared is not { } previous || previous.Target == target || !File.Exists(PackagePath(previous.Asset))) return;
            try
            {
                var original = PackagePath(previous.Asset);
                Directory.CreateDirectory(ParkingFolder);
                var parked = Path.Combine(ParkingFolder, Path.GetFileName(original));
                File.Move(original, parked, overwrite: true);
                _parked = (original, parked);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Not parked: the download still goes on, only the safety net for the older package is missing
                DesktopLog.Warn($"Das bereite Paket {previous.Asset.FileName} konnte nicht beiseitegelegt werden: {ex.Message}");
            }
        }
    }

    /// <summary>The attempt is over: a success makes the parked package obsolete, anything else brings it back to the package folder (also called before applying).</summary>
    private void FinishParking(bool obsolete)
    {
        lock (_gate)
        {
            if (_parked is not { } parked) return;
            _parked = null;
            try
            {
                if (!obsolete && !File.Exists(parked.Original)) File.Move(parked.Parked, parked.Original);
                else File.Delete(parked.Parked);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DesktopLog.Warn($"Das beiseitegelegte Paket {Path.GetFileName(parked.Parked)} konnte nicht zurückgelegt werden: {ex.Message}");
            }
        }
    }

    private IVelopackLocator Locator => _locator ?? VelopackLocator.Current;

    private string PackagePath(VelopackAsset asset) => Path.Combine(Locator.PackagesDir ?? throw new InvalidOperationException("Der Paketordner der Installation ist unbekannt."), Path.GetFileName(asset.FileName));

    // ---- target and source ----

    /// <summary>Tag, package version and package channel must be the ones one release tag maps to (the same mapping the backend and the release script use).</summary>
    internal static void CheckTarget(DesktopUpdateTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!PackVersion.TryFromTag(target.Tag, out var pack))
            throw new ArgumentException($"Der Tag \"{target.Tag}\" hat keine Form, aus der ein Windows-Paket entsteht.", nameof(target));
        if (pack.Version != target.PackVersion || pack.PackageChannel != target.PackageChannel)
            throw new ArgumentException($"Tag {target.Tag} gehört zu Paket {pack.Version} im Kanal {pack.PackageChannel}, nicht zu {target.PackVersion} im Kanal {target.PackageChannel}.", nameof(target));
    }

    private TaggedReleaseSource CreateSource(DesktopUpdateTarget target) =>
        new(TaggedReleaseSource.BaseUrl(_repositoryUrl, _testSource, target.Tag), target.PackVersion, _downloader ?? DefaultDownloader(_testSource));

    private static IFileDownloader DefaultDownloader(Uri? testSource) =>
        testSource is { Scheme: "file" } ? new LocalFolderDownloader(testSource.LocalPath) : new HttpClientFileDownloader();

    // ---- apply ----

    public bool ApplyPrepared(bool restart)
    {
        // A download of a newer package may still be winding down: the package that is prepared must be where the updater looks for it
        FinishParking(obsolete: false);
        Prepared? prepared;
        lock (_gate) prepared = _prepared;
        if (prepared is null) return false;
        var file = PackagePath(prepared.Asset);
        if (!File.Exists(file)) throw new FileNotFoundException($"Das vorbereitete Paket fehlt im Paketordner: {file}", file);
        _apply(prepared.Manager, prepared.Asset, restart);
        return true;
    }

    // The updater waits for this process to end (60 s), replaces the program and optionally starts it again. A restart shows its own
    // progress window; an update booked for the close installs silently and does not start the program.
    private static void StartUpdater(UpdateManager manager, VelopackAsset asset, bool restart) =>
        manager.WaitExitThenApplyUpdates(asset, silent: !restart, restart: restart, restartArgs: []);

    // ---- pieces ----

    private sealed record Prepared(DesktopUpdateTarget Target, UpdateManager Manager, VelopackAsset Asset);

    /// <summary>One download that several callers can wait for; it is cancelled when the last of them has left.</summary>
    private sealed class Run(DesktopUpdateTarget target)
    {
        private readonly object _lock = new();
        private readonly CancellationTokenSource _cts = new();
        private readonly List<IProgress<DesktopDownloadProgress>> _sinks = [];
        private DesktopDownloadProgress? _last;
        private int _waiters;

        public DesktopUpdateTarget Target { get; } = target;

        public Task Task { get; set; } = Task.CompletedTask;

        public CancellationToken Token => _cts.Token;

        public bool Cancelling => _cts.IsCancellationRequested;

        public void Join(IProgress<DesktopDownloadProgress> sink)
        {
            DesktopDownloadProgress? last;
            lock (_lock)
            {
                _waiters++;
                _sinks.Add(sink);
                last = _last;
            }
            // A latecomer starts at where the download is
            if (last is not null) sink.Report(last);
        }

        public void Leave()
        {
            bool none;
            lock (_lock) none = --_waiters <= 0;
            if (none) _cts.Cancel();
        }

        public void Report(DesktopDownloadProgress value)
        {
            IProgress<DesktopDownloadProgress>[] sinks;
            lock (_lock)
            {
                _last = value;
                sinks = [.. _sinks];
            }
            foreach (var sink in sinks) sink.Report(value);
        }
    }
}

/// <summary>
/// The package feed of exactly one release: <c>releases.&lt;channel&gt;.json</c> and the packages sit side by side under one base address
/// (<c>https://github.com/&lt;owner&gt;/&lt;repo&gt;/releases/download/&lt;tag&gt;/</c> for GitHub). The checksums in that feed are what Velopack
/// verifies a download against. Only the full package of the version the backend asked for is passed on, so Velopack cannot pick another one.
/// </summary>
internal sealed class TaggedReleaseSource(string baseUrl, string packVersion, IFileDownloader downloader) : IUpdateSource
{
    public static string BaseUrl(string repositoryUrl, Uri? testSource, string tag) =>
        testSource is null
            ? $"{repositoryUrl.TrimEnd('/')}/releases/download/{Uri.EscapeDataString(tag)}/"
            : new Uri(new Uri(testSource.AbsoluteUri.TrimEnd('/') + "/"), Uri.EscapeDataString(tag) + "/").AbsoluteUri;

    public async Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger, string? appId, string channel, Guid? stagingId = null, VelopackAsset? latestLocalRelease = null)
    {
        var bytes = await downloader.DownloadBytes($"{baseUrl}{FeedName(channel)}").ConfigureAwait(false);
        var feed = VelopackAssetFeed.FromJson(Encoding.UTF8.GetString(bytes).TrimStart('﻿'));
        // Exactly this release's full package, of this program (a feed that names another package id is not ours)
        feed.Assets = [.. feed.Assets.Where(a => a.Type == VelopackAssetType.Full && PackVersion.Compare(a.Version.ToString(), packVersion) == 0 &&
                                                (appId is null || string.Equals(a.PackageId, appId, StringComparison.Ordinal)))];
        return feed;
    }

    public Task DownloadReleaseEntry(IVelopackLogger logger, VelopackAsset releaseEntry, string localFile, Action<int> progress, CancellationToken cancelToken = default)
    {
        // The file name comes from the feed: a name with a path in it never leaves the release's folder
        if (releaseEntry.FileName != Path.GetFileName(releaseEntry.FileName) || releaseEntry.FileName.Contains('/') || releaseEntry.FileName.Contains('\\'))
            throw new InvalidDataException($"Der Dateiname {releaseEntry.FileName} im Feed ist nicht zulässig.");
        return downloader.DownloadFile($"{baseUrl}{Uri.EscapeDataString(releaseEntry.FileName)}", localFile, progress, cancelToken: cancelToken);
    }

    private static string FeedName(string channel) => ReleaseOffers.FeedAssetNameOf(Uri.EscapeDataString(channel));
}

/// <summary>The check of a package file against its feed entry: size and SHA-256 (SHA-1 only for an entry that has no SHA-256).</summary>
internal static class PackageFile
{
    public static async Task<bool> IsValidAsync(string path, VelopackAsset asset)
    {
        if (!File.Exists(path)) return false;
        if (asset.Size > 0 && new FileInfo(path).Length != asset.Size) return false;
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        if (!string.IsNullOrEmpty(asset.SHA256))
            return string.Equals(Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream).ConfigureAwait(false)), asset.SHA256, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(asset.SHA1))
            return string.Equals(Convert.ToHexString(await System.Security.Cryptography.SHA1.HashDataAsync(stream).ConfigureAwait(false)), asset.SHA1, StringComparison.OrdinalIgnoreCase);
        // An entry without any checksum cannot be confirmed
        return false;
    }
}

/// <summary>Reads a test feed from a local folder (<c>file:///</c> addresses below a root folder); a missing file answers like a 404.</summary>
internal sealed class LocalFolderDownloader(string root) : IFileDownloader
{
    private readonly string _root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

    public async Task DownloadFile(string url, string targetFile, Action<int> progress, IDictionary<string, string>? headers = null, double timeout = 30, CancellationToken cancelToken = default)
    {
        var source = Resolve(url);
        await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        await using var output = new FileStream(targetFile, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        var buffer = new byte[81920];
        long done = 0;
        int read;
        progress(0);
        while ((read = await input.ReadAsync(buffer, cancelToken).ConfigureAwait(false)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancelToken).ConfigureAwait(false);
            done += read;
            progress(input.Length == 0 ? 100 : (int)(done * 100 / input.Length));
        }
        progress(100);
    }

    public Task<byte[]> DownloadBytes(string url, IDictionary<string, string>? headers = null, double timeout = 30) =>
        File.ReadAllBytesAsync(Resolve(url));

    public Task<string> DownloadString(string url, IDictionary<string, string>? headers = null, double timeout = 30) =>
        File.ReadAllTextAsync(Resolve(url));

    private string Resolve(string url)
    {
        var path = Path.GetFullPath(new Uri(url).LocalPath);
        // Never outside the folder the test named
        if (!path.StartsWith(_root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException($"{url} liegt außerhalb des Testordners.");
        if (!File.Exists(path)) throw new HttpRequestException($"{path} fehlt.", null, HttpStatusCode.NotFound);
        return path;
    }
}
