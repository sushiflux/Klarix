using System.Text.RegularExpressions;
using Klarix.Api.Data.Models;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Klarix.Api.Versioning;

namespace Klarix.Api.Desktop;

// The state machine of the Windows program's own update. The backend decides (schedule, channel, offer, never a downgrade,
// the error state); the host only moves the bits through IDesktopHost (download and verify exactly one package, close and
// apply, apply on the next close).
//
// The rules, one place each:
//  - a check that finds an update starts its download at once (OfferFound); the user only restarts;
//  - "ready" stays ready while a check looks for a newer one; a newer download replaces it only once it is verified, and
//    until then the older package is the fallback;
//  - a failed newer download keeps the older package ready and names the newer version in `newerFailed`;
//  - the wish "install when the program closes" carries over to the newer package once that one is ready;
//  - a failed download with nothing ready is state "failed"; the next due check or "Erneut versuchen" tries again;
//  - no check while a package downloads or the restart runs (BlocksChecks);
//  - a downloaded package is never installed by itself: only the restart, or the wish for the next close.
// Registered as a singleton in the Windows program only.
public sealed partial class DesktopUpdateCoordinator(
    IDesktopHost host,
    DesktopRuntime runtime,
    VersionService version,
    IDatabaseBackup backup,
    SyncStateService syncs,
    IServiceProvider services,
    IHostApplicationLifetime lifetime,
    ILogger<DesktopUpdateCoordinator> logger) : IHostedService
{
    public const string BackupReason = "before-update";

    // The backup on close must finish well inside the 60 seconds the host gives the server to stop.
    private static readonly TimeSpan ExitBackupTimeout = TimeSpan.FromSeconds(40);

    private enum Phase { Idle, Downloading, Ready, Failed }

    private sealed record Failure(string Code, Msg Message, string ErrorId, string? Details);

    private readonly object _lock = new();
    // Serializes every change of the host's apply-on-exit flag together with the read of _installOnExit it follows, so two
    // callers cannot land in the wrong order and leave the host and the coordinator disagreeing (the host would then install
    // a package on close without the backup the coordinator makes only for its own wish). Lock order: _hostFlag, then _lock.
    private readonly object _hostFlag = new();
    private Phase _phase = Phase.Idle;
    // The package being downloaded, ready, or failed.
    private DesktopOffer? _known;
    // The ready package while a newer one downloads: still installable until the newer one is verified.
    private DesktopOffer? _fallback;
    // A newer package whose download failed while `_known` stayed ready.
    private DesktopOffer? _failedNewer;
    private Failure? _newerFailure;
    private Failure? _failure;
    private bool _installOnExit;
    private int _percent;
    private bool _verifying;
    private bool _applying;
    // True once the backup of the running "Jetzt neu starten" is done; only then does the close not need its own backup.
    private bool _restartBackedUp;
    private CancellationTokenSource? _downloadCts;
    private Task _download = Task.CompletedTask;
    private int _windowShown;

    // ── What the check service asks ───────────────────────────

    // The channel the installation follows (set at the first start, not the running build's): a nightly user who received a
    // release package keeps getting nightlies.
    public BuildChannel OfferChannel =>
        ReleaseOffers.TryParseChannelName(runtime.InstallationChannel, out var channel) && channel is BuildChannel.Release or BuildChannel.Nightly
            ? channel
            : BuildChannel.Release;

    // Test runs of the program only: the release list is read from this loopback address instead of GitHub (the host validated
    // it: http on 127.0.0.1 or a local folder; a folder cannot answer the release list, so only the address counts here).
    public string? TestApiBase =>
        runtime.TestUpdateSource is { IsAbsoluteUri: true, Scheme: "http", IsLoopback: true } source
            ? source.GetLeftPart(UriPartial.Path).TrimEnd('/')
            : null;

    // A development build or a copy that was not installed with the setup never updates.
    public bool Unsupported => UnsupportedReason is not null;

    public string? UnsupportedReason =>
        version.IsDev ? "dev" : DesktopTargets.UnsupportedReasonOf(host.UpdateSupport);

    // No automatic or manual check starts while a package downloads or the restart runs.
    public bool BlocksChecks
    {
        get { lock (_lock) return _phase == Phase.Downloading || _applying; }
    }

    // True when the last download failed and nothing else is ready: the next due check should try again even where the
    // schedule would otherwise wait.
    public bool NeedsDownloadRetry
    {
        get { lock (_lock) return _phase == Phase.Failed || _failedNewer is not null; }
    }

    public bool WindowWasShown => Volatile.Read(ref _windowShown) == 1;

    // Looked up when needed: the check service takes this coordinator in its constructor, so it cannot be a constructor argument here.
    private UpdateCheckService Checks => services.GetRequiredService<UpdateCheckService>();

    // Waits for the download that runs now (none: returns at once). For tests and for the shutdown.
    public Task DownloadCompletion
    {
        get { lock (_lock) return _download; }
    }

    // ── The window ─────────────────────────────────────────────

    // The host calls this once the page reported that the window is shown: the check of the schedule "at every start" (and
    // the first one of daily and weekly) runs now, not at the start of the server. Once per program run.
    public void WindowShown() => _ = WindowShownAsync();

    public async Task WindowShownAsync()
    {
        if (Interlocked.Exchange(ref _windowShown, 1) == 1) return;
        try
        {
            await Checks.AutoCheckAsync(atStart: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Die Update-Prüfung nach dem Öffnen des Fensters ist fehlgeschlagen.");
        }
    }

    // ── The offer of a successful check ───────────────────────

    // Called by the check service after every successful check: the newest offer that is newer than the running build, or null.
    public void OfferFound(DesktopOffer? offer)
    {
        lock (_lock)
        {
            if (Unsupported || _applying || _phase == Phase.Downloading) return;

            // Never a downgrade, checked by Klarix itself (the app's order is checked by the check service; this is the
            // package order, the same one the installer library uses).
            if (offer is not null && !IsNewerThanInstalled(offer))
            {
                logger.LogInformation("Das Angebot {Version} ist nicht neuer als die installierte Version und wird verworfen.", offer.Display);
                offer = null;
            }

            switch (_phase)
            {
                case Phase.Ready:
                    if (offer is null || _known is null || !IsNewerPackage(offer, _known))
                    {
                        // Nothing newer than the ready package any more: its failed successor is no longer offered.
                        if (_failedNewer is not null)
                        {
                            logger.LogInformation("{Version} wird nicht mehr angeboten, {Ready} bleibt bereit.", _failedNewer.Display, _known?.Display);
                            _failedNewer = null;
                            _newerFailure = null;
                        }
                        return;
                    }
                    logger.LogInformation("Ein neueres Update ({Version}) wird geladen; {Ready} bleibt bis dahin installierbar.", offer.Display, _known.Display);
                    _fallback = _known;
                    StartDownloadLocked(offer);
                    return;

                case Phase.Failed:
                    if (offer is null)
                    {
                        // The update is gone from the source: the failure is history.
                        _phase = Phase.Idle;
                        _known = null;
                        _failure = null;
                        return;
                    }
                    StartDownloadLocked(offer);
                    return;

                default:
                    if (offer is not null) StartDownloadLocked(offer);
                    return;
            }
        }
    }

    // The installed build as a package version: a candidate must be newer than it.
    private bool IsNewerThanInstalled(DesktopOffer offer) =>
        PackVersion.Of(version.Parsed, version.Channel) is not { } installed || PackVersion.IsNewer(offer.Pack.Version, installed);

    private static bool IsNewerPackage(DesktopOffer candidate, DesktopOffer current) =>
        PackVersion.IsNewer(candidate.Pack.Version, current.Pack.Version);

    // ── Download ───────────────────────────────────────────────

    private void StartDownloadLocked(DesktopOffer offer)
    {
        _known = offer;
        _phase = Phase.Downloading;
        _percent = 0;
        _verifying = false;
        _failure = null;
        _failedNewer = null;
        _newerFailure = null;
        var cts = new CancellationTokenSource();
        _downloadCts = cts;
        logger.LogInformation("Das Herunterladen von {Version} beginnt (Kanal {Channel}).", offer.Display, offer.Pack.PackageChannel);
        _download = Task.Run(() => RunDownloadAsync(offer, cts));
    }

    private async Task RunDownloadAsync(DesktopOffer offer, CancellationTokenSource cts)
    {
        var target = new DesktopUpdateTarget(offer.Tag, offer.Pack.PackageChannel, offer.Pack.Version);
        try
        {
            await host.PrepareUpdateAsync(target, new ProgressSink(this, offer), cts.Token).ConfigureAwait(false);
            bool carryOver;
            lock (_lock)
            {
                if (!ReferenceEquals(_known, offer)) return;
                _phase = Phase.Ready;
                _fallback = null;
                _failedNewer = null;
                _newerFailure = null;
                _percent = 100;
                _verifying = false;
                carryOver = _installOnExit;
            }
            logger.LogInformation("{Version} ist geladen und geprüft{Exit}.", offer.Display, carryOver ? "; die Installation beim Beenden bleibt vorgemerkt" : "");
            // The wish to install on close carries over to the newer package: tell the host again (idempotent). The host is made
            // to follow the wish as it is now, not as it was above: it may have been taken back in between.
            if (carryOver) TrySyncHostApplyOnExit();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            lock (_lock)
            {
                if (!ReferenceEquals(_known, offer)) return;
                FallBackLocked();
            }
            logger.LogInformation("Das Herunterladen von {Version} wurde abgebrochen.", offer.Display);
        }
        catch (Exception ex)
        {
            var failure = Classify(ex, offer);
            logger.LogWarning(ex, "Fehler-ID {ErrorId}: Das Herunterladen von {Version} ist fehlgeschlagen ({Code}).",
                failure.ErrorId, offer.Display, failure.Code);
            lock (_lock)
            {
                if (!ReferenceEquals(_known, offer)) return;
                _verifying = false;
                if (_fallback is { } older)
                {
                    // The older package is still on disk: it stays ready (and scheduled, if it was); the newer one can be retried.
                    _failedNewer = offer;
                    _newerFailure = failure;
                    _known = older;
                    _fallback = null;
                    _phase = Phase.Ready;
                    logger.LogInformation("{Ready} bleibt {State}.", older.Display, _installOnExit ? "zum Beenden vorgemerkt" : "bereit");
                }
                else
                {
                    // Nothing is downloaded now, so there is nothing to install on close.
                    _installOnExit = false;
                    _failure = failure;
                    _phase = Phase.Failed;
                }
            }
        }
        finally
        {
            cts.Dispose();
        }
    }

    // After a cancelled download: the older package is the state again, or nothing.
    private void FallBackLocked()
    {
        _verifying = false;
        if (_fallback is { } older)
        {
            _known = older;
            _fallback = null;
            _phase = Phase.Ready;
        }
        else
        {
            _known = null;
            _phase = Phase.Idle;
            _installOnExit = false;
        }
    }

    [GeneratedRegex(@"checksum|sha-?256|size did not match|update package is invalid|hash", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VerificationWording();

    private static Failure Classify(Exception ex, DesktopOffer offer)
    {
        var errorId = ApiError.NewErrorId();
        var kind = ex switch
        {
            DesktopUpdateException known => known.Failure,
            _ when VerificationWording().IsMatch(ex.Message) => DesktopUpdateFailure.ChecksumFailed,
            _ => DesktopUpdateFailure.DownloadFailed,
        };
        var (code, message) = kind switch
        {
            DesktopUpdateFailure.ChecksumFailed => (ErrorCodes.UpdateDesktopChecksumFailed, Messages.UpdateDesktop.ChecksumFailed),
            DesktopUpdateFailure.NoPackage => (ErrorCodes.UpdateDesktopNoPackage, Messages.UpdateDesktop.NoPackage),
            DesktopUpdateFailure.DowngradeRefused => (ErrorCodes.UpdateDesktopDowngradeRefused, Messages.UpdateDesktop.DowngradeRefused),
            _ => (ErrorCodes.UpdateDesktopDownloadFailed, Messages.UpdateDesktop.DownloadFailed),
        };
        return new Failure(code, message.With(offer.Display, errorId), errorId, $"{ex.GetType().FullName}: {ex.Message}");
    }

    private void OnProgress(DesktopOffer offer, DesktopDownloadProgress progress)
    {
        lock (_lock)
        {
            if (_phase != Phase.Downloading || !ReferenceEquals(_known, offer)) return;
            _percent = Math.Clamp(progress.Percent, 0, 100);
            _verifying = progress.Verifying;
        }
    }

    private sealed class ProgressSink(DesktopUpdateCoordinator owner, DesktopOffer offer) : IProgress<DesktopDownloadProgress>
    {
        // Synchronous on purpose (Progress<T> posts to a synchronization context): the state is current when the host returns.
        public void Report(DesktopDownloadProgress value) => owner.OnProgress(offer, value);
    }

    // ── The state for the page ─────────────────────────────────

    public DesktopUpdateDto Describe(UiLanguage language)
    {
        if (UnsupportedReason is { } reason)
            return new DesktopUpdateDto("unsupported", reason, null, null, null, null, null, null, null);

        lock (_lock)
        {
            var known = _known;
            switch (_phase)
            {
                case Phase.Downloading when known is not null:
                    return Of(_verifying ? "verifying" : "downloading", known, _percent, known.PackageBytes, null, null);
                case Phase.Ready when known is not null:
                    return Of(_installOnExit ? "scheduled" : "ready", known, null, known.PackageBytes, null,
                        _failedNewer is { } newer && _newerFailure is { } failure
                            ? new DesktopNewerFailedDto(newer.Version, newer.Display, ToDto(failure, language))
                            : null);
                case Phase.Failed when known is not null && _failure is { } failed:
                    return Of("failed", known, null, known.PackageBytes, ToDto(failed, language), null);
                default:
                    return new DesktopUpdateDto("idle", null, null, null, null, null, null, null, null);
            }
        }

        static DesktopUpdateDto Of(string state, DesktopOffer o, int? percent, long? bytes, UpdateErrorDto? error, DesktopNewerFailedDto? newer) =>
            new(state, null, o.Version, o.Display, ReleaseOffers.ChannelNameOf(o.Channel), percent, bytes, error, newer);
    }

    private static UpdateErrorDto ToDto(Failure failure, UiLanguage language) =>
        new(failure.Code, failure.Message.In(language), failure.ErrorId, failure.Details);

    // ── Requests of the admin ──────────────────────────────────

    // "Erneut versuchen": the failed package again (the host reads its feed afresh), or the failed newer one.
    public DesktopUpdateOutcome Retry()
    {
        lock (_lock)
        {
            if (Unsupported) return NotSupported();
            if (_applying || _phase == Phase.Downloading) return Refuse(ErrorCodes.UpdateDesktopInProgress, Messages.UpdateDesktop.InProgress);
            if (_phase == Phase.Failed && _known is { } failed)
            {
                StartDownloadLocked(failed);
                return DesktopUpdateOutcome.Ok;
            }
            if (_phase == Phase.Ready && _failedNewer is { } newer)
            {
                _fallback = _known;
                StartDownloadLocked(newer);
                return DesktopUpdateOutcome.Ok;
            }
            return Refuse(ErrorCodes.UpdateDesktopNoPackage, Messages.UpdateDesktop.NothingToRetry);
        }
    }

    // "Jetzt neu starten": the pre-update backup first (nothing is installed without it), then the host closes the program,
    // applies the package and starts it again.
    public async Task<DesktopUpdateOutcome> RestartAsync(bool confirmRunningWork, int? userId, string userName, CancellationToken ct)
    {
        DesktopOffer ready;
        lock (_lock)
        {
            if (Unsupported) return NotSupported();
            if (_applying || _phase == Phase.Downloading) return Refuse(ErrorCodes.UpdateDesktopInProgress, Messages.UpdateDesktop.InProgress);
            if (_phase != Phase.Ready || _known is null) return Refuse(ErrorCodes.UpdateDesktopNoPackage, Messages.UpdateDesktop.NothingToInstall);

            var running = syncs.CountActive();
            if (running > 0 && !confirmRunningWork)
                return Refuse(ErrorCodes.UpdateDesktopRunningWork,
                    running == 1 ? Messages.UpdateDesktop.RunningWorkOne : Messages.UpdateDesktop.RunningWorkMany.With(running));

            _applying = true;
            ready = _known;
        }

        var detail = $"{version.EntryVersion} → {ready.Version} (Windows-Programm, Kanal {ready.Pack.PackageChannel})";
        await LogActivityAsync(userId, userName, LogActions.UpdateRequested, LogCategories.Admin, detail);

        try
        {
            await backup.CreateAsync(BackupReason, ct).ConfigureAwait(false);
            lock (_lock) _restartBackedUp = true;
        }
        catch (Exception ex)
        {
            lock (_lock) { _applying = false; _restartBackedUp = false; }
            var failure = BackupErrors.Wrap(ex);
            var errorId = BackupErrors.ErrorIdOf(failure) ?? ApiError.NewErrorId();
            logger.LogError(ex, "Fehler-ID {ErrorId}: Die Datensicherung vor dem Update ist fehlgeschlagen, es wird nichts installiert.", errorId);
            await LogActivityAsync(userId, userName, LogActions.UpdateFailed, LogCategories.Error,
                $"{ErrorCodes.UpdateDesktopBackupFailed}, nichts installiert");
            return new DesktopUpdateOutcome(
                new AppError(ErrorCodes.UpdateDesktopBackupFailed, Messages.UpdateDesktop.BackupFailed.With(failure.UserMessage, errorId), BackupErrors.Status(failure.Code)),
                errorId, ex);
        }

        try
        {
            host.CloseAndApplyUpdate();
        }
        catch (Exception ex)
        {
            lock (_lock) { _applying = false; _restartBackedUp = false; }
            var errorId = ApiError.NewErrorId();
            logger.LogError(ex, "Fehler-ID {ErrorId}: Das Programm konnte das Update {Version} nicht starten.", errorId, ready.Display);
            await LogActivityAsync(userId, userName, LogActions.UpdateFailed, LogCategories.Error,
                $"{ErrorCodes.UpdateDesktopApplyFailed}, nichts installiert");
            return new DesktopUpdateOutcome(
                new AppError(ErrorCodes.UpdateDesktopApplyFailed, Messages.UpdateDesktop.ApplyFailed.With(errorId), StatusCodes.Status500InternalServerError),
                errorId, ex);
        }

        logger.LogInformation("{Version} wird installiert; das Programm beendet sich und startet neu.", ready.Display);
        return DesktopUpdateOutcome.Ok;
    }

    // "Beim Beenden installieren" (true) and "Vormerkung aufheben" (false).
    public async Task<DesktopUpdateOutcome> SetApplyOnExitAsync(bool enabled, int? userId, string userName)
    {
        var (outcome, ready) = ChangeWish(enabled);
        if (outcome is not null) return outcome;

        logger.LogInformation("Die Installation von {Version} beim Beenden ist {Action}.", ready?.Display ?? "?", enabled ? "vorgemerkt" : "zurückgenommen");
        await LogActivityAsync(userId, userName, LogActions.SettingsSaved, LogCategories.Admin,
            enabled ? "Update beim Beenden installieren: ein" : "Update beim Beenden installieren: aus");
        return DesktopUpdateOutcome.Ok;
    }

    // The change of the wish and the call to the host are one step under _hostFlag: a second request waits for the first, so
    // the last request is also the last one the host hears. Returns null for the outcome when the change was made.
    private (DesktopUpdateOutcome? Outcome, DesktopOffer? Ready) ChangeWish(bool enabled)
    {
        lock (_hostFlag)
        {
            DesktopOffer? ready;
            lock (_lock)
            {
                if (Unsupported) return (NotSupported(), null);
                if (_applying) return (Refuse(ErrorCodes.UpdateDesktopInProgress, Messages.UpdateDesktop.InProgress), null);
                if (enabled)
                {
                    // Only a ready package can be scheduled; while a newer one downloads, the wish that already exists stays.
                    if (_installOnExit) return (DesktopUpdateOutcome.Ok, null);
                    if (_phase != Phase.Ready || _known is null) return (Refuse(ErrorCodes.UpdateDesktopNoPackage, Messages.UpdateDesktop.NothingToInstall), null);
                }
                else if (!_installOnExit)
                {
                    return (DesktopUpdateOutcome.Ok, null);
                }
                ready = _known;
                _installOnExit = enabled;
            }

            try
            {
                host.SetApplyUpdateOnExit(enabled);
            }
            catch (Exception ex)
            {
                // Nobody else changed the wish meanwhile (_hostFlag is held), so putting it back is exact.
                lock (_lock) _installOnExit = !enabled;
                var errorId = ApiError.NewErrorId();
                logger.LogError(ex, "Fehler-ID {ErrorId}: Die Installation beim Beenden konnte nicht {Action} werden.", errorId, enabled ? "vorgemerkt" : "zurückgenommen");
                return (new DesktopUpdateOutcome(
                    new AppError(ErrorCodes.UpdateDesktopApplyFailed, Messages.UpdateDesktop.ApplyFailed.With(errorId), StatusCodes.Status500InternalServerError),
                    errorId, ex), null);
            }
            return (null, ready);
        }
    }

    private DesktopUpdateOutcome NotSupported() =>
        Refuse(ErrorCodes.UpdateDesktopNotSupported,
            UnsupportedReason == "dev" ? Messages.UpdateDesktop.NotSupportedDev : Messages.UpdateDesktop.NotSupportedNotInstalled);

    private static DesktopUpdateOutcome Refuse(string code, Msg message) =>
        new(new AppError(code, message, StatusCodes.Status409Conflict));

    // ── Close of the program ───────────────────────────────────

    public Task StartAsync(CancellationToken cancellationToken)
    {
        lifetime.ApplicationStopping.Register(OnStopping);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // The program closes normally. A running download is cancelled (the older package, if one is ready, is what the host then
    // applies). When the user asked for "install on close", the pre-update backup is made now, while the database still
    // works; if it fails, the wish is withdrawn from the host, so nothing is installed without a backup.
    private void OnStopping()
    {
        CancellationTokenSource? running;
        bool backupNow;
        lock (_lock)
        {
            running = _phase == Phase.Downloading ? _downloadCts : null;
            // The restart made its backup already. A restart whose backup is still running (or was cut off) has not: the close makes
            // its own, otherwise the host would install the scheduled package without one.
            backupNow = _installOnExit && !_restartBackedUp && (_phase == Phase.Ready || (_phase == Phase.Downloading && _fallback is not null));
        }
        try { running?.Cancel(); }
        catch (ObjectDisposedException) { /* the download ended at the same moment */ }
        if (!backupNow) return;

        try
        {
            using var timeout = new CancellationTokenSource(ExitBackupTimeout);
            // The close of the program may run on a thread with a synchronization context (the window's UI thread). Blocking such
            // a thread on async work whose continuations are posted back to it is a deadlock, so the work runs on the thread
            // pool (no context there) and only this thread waits.
            Task.Run(() => backup.CreateAsync(BackupReason, timeout.Token)).GetAwaiter().GetResult();
            logger.LogInformation("Datensicherung vor der Installation beim Beenden angelegt.");
        }
        catch (Exception ex)
        {
            var errorId = ApiError.NewErrorId();
            logger.LogError(ex, "Fehler-ID {ErrorId}: Die Datensicherung vor der Installation beim Beenden ist fehlgeschlagen; das Update wird nicht installiert.", errorId);
            lock (_lock) _installOnExit = false;
            TrySyncHostApplyOnExit();
            // Same reason as above: off the UI context.
            _ = Task.Run(() => LogActivityAsync(null, "System", LogActions.UpdateFailed, LogCategories.Error,
                $"{ErrorCodes.UpdateDesktopBackupFailed}, nichts installiert")).Wait(TimeSpan.FromSeconds(5));
        }
    }

    // Makes the host's flag equal to the wish as it is at this moment (read and call under _hostFlag).
    private void TrySyncHostApplyOnExit()
    {
        lock (_hostFlag)
        {
            bool on;
            lock (_lock) on = _installOnExit;
            try
            {
                host.SetApplyUpdateOnExit(on);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Das Programm konnte die Installation beim Beenden nicht auf {State} setzen.", on ? "ein" : "aus");
            }
        }
    }

    // The audit row of an action. Never lets a failure of the log turn into a failure of the update.
    private async Task LogActivityAsync(int? userId, string userName, string action, string category, string detail)
    {
        try
        {
            await using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
            if (scope.ServiceProvider.GetService<ActivityLogService>() is { } log)
                await log.LogAsync(userId, userName, action, category, detail: detail);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Der Eintrag im Aktivitätsprotokoll konnte nicht geschrieben werden.");
        }
    }
}

// The answer of a request to the coordinator: Ok, or the refusal / failure the controller turns into an API error.
public sealed record DesktopUpdateOutcome(AppError? Error, string? ErrorId = null, Exception? Exception = null)
{
    public static readonly DesktopUpdateOutcome Ok = new((AppError?)null);
}
