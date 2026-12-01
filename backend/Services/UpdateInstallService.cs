using System.Text;
using Klarix.Api.Data.Models;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Versioning;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

// ── What the API shows about the updater and its runs ───────

public sealed record UpdateRequesterDto(int UserId, string UserName);

public sealed record UpdateStepDto(string Id, string State, DateTime? StartedAt, DateTime? EndedAt);

// `Message` is written by the app from the updater's code and params in the language of the request, `Details`
// is the updater's technical text (administrators only anyway: the endpoints are admin-only).
public sealed record UpdateRunDto(
    string RunId,
    string State,               // queued (only the app reports it) | idle | running | succeeded | refused | failed | rolled_back | rollback_failed | interrupted
    string? Step,
    int StepIndex,
    int StepCount,
    int Progress,
    IReadOnlyList<UpdateStepDto> Steps,
    string? FromVersion,
    string? TargetVersion,
    bool AppOffline,
    bool? MigrationsRan,
    bool? DatabaseRestored,
    string? BackupFile,
    DateTime? StartedAt,
    DateTime UpdatedAt,
    DateTime? FinishedAt,
    UpdateRequesterDto? RequestedBy,
    UpdateErrorDto? Error);

// `Problem` is set only when the app itself cannot use the exchange folder: "access_denied" (the operating system refuses
// the app's user the folder or its files, in practice a PUID/PGID that differs from the updater's). The updater may be
// running fine then, so `present: false` alone would mislead.
public sealed record UpdaterInfoDto(bool Present, string? Version, bool ProtocolOk, bool Ready, string? NotReadyCode, string? Problem = null);

// mode: one_click | manual | platform | none
public sealed record UpdateInstallDto(string Mode, UpdaterInfoDto? Updater, UpdateRunDto? Run);

// What the heartbeat file says, judged at one moment.
public sealed record UpdaterState(bool Present, string? Version, bool ProtocolOk, bool Ready, string? NotReadyCode, bool AccessDenied = false)
{
    public static readonly UpdaterState Absent = new(false, null, false, false, null);

    // The heartbeat could not be read because the operating system refused the access (not "no heartbeat").
    public static readonly UpdaterState Denied = new(false, null, false, false, null, AccessDenied: true);
}

// A request.json that is lying in the folder: parsed when it is ours, `Request` null when it is unreadable, too large,
// a symlink or does not fit the layout (then it is foreign: it still blocks and is removed after the same time).
// `Written` is the time in the request, or the file's time when there is no readable request.
public sealed record PendingRequest(UpdateRequest? Request, DateTime Written);

// The folder shared with the updater (`KLARIX_UPDATE_DIR`, default /update) and everything the app does in it
//: reading the heartbeat and the status, writing and withdrawing the request, reading a run's log.
// Every read is bounded and refuses a symlink; every file is parsed by UpdateProtocol (strict layout) before
// anything of it is used; the request is written atomically (temp file, flush, rename without replacing).
// The folder is the only channel between the app and the updater, so what comes out of it is treated as input.
public sealed class UpdateExchange(IConfiguration config, TimeProvider time, ILogger<UpdateExchange> logger)
{
    public const string DirectoryVariable = "KLARIX_UPDATE_DIR";
    public const string DefaultDirectory = "/update";
    public const int MaxLogBytes = 256 * 1024;

    private readonly Dictionary<string, string> _reportedBad = new(StringComparer.Ordinal);
    private readonly object _reportedLock = new();

    // One request at a time: install, the 60-second withdrawal and the run's bookkeeping take this gate.
    public SemaphoreSlim Gate { get; } = new(1, 1);

    public string Directory =>
        Path.GetFullPath(config[DirectoryVariable] is { Length: > 0 } configured ? configured.Trim() : DefaultDirectory);

    public DateTime Now => time.GetUtcNow().UtcDateTime;

    private string PathOf(string name) => Path.Combine(Directory, name);

    private enum Outcome { Ok, Missing, Symlink, TooLarge, Unreadable, AccessDenied }

    // How files of the folder are opened. A seam for the tests: a refused access (the PUID/PGID case) cannot be made to
    // happen on every platform and as every user, so the tests let the opening fail the way the operating system does.
    public Func<string, FileStreamOptions, FileStream> OpenFile { get; init; } = (path, options) => new FileStream(path, options);

    private static FileStreamOptions ReadOptions() => new()
    {
        Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.ReadWrite | FileShare.Delete,
    };

    // The bytes of a file in the folder, at most `max`. Never follows a symlink (the leaf is checked first, so a
    // dangling link is a "symlink", not "missing").
    private (Outcome Outcome, byte[]? Bytes, FileInfo Info) ReadBounded(string path, int max)
    {
        var info = new FileInfo(path);
        try
        {
            if (info.LinkTarget is not null) return (Outcome.Symlink, null, info);
            if (!info.Exists) return (ProbeMissing(path), null, info);
            if (info.Length > max) return (Outcome.TooLarge, null, info);

            using var stream = OpenFile(path, ReadOptions());
            var buffer = new byte[max + 1];
            var total = 0;
            int read;
            while (total < buffer.Length && (read = stream.Read(buffer, total, buffer.Length - total)) > 0) total += read;
            // The file grew between the size check and the read: still not accepted.
            return total > max ? (Outcome.TooLarge, null, info) : (Outcome.Ok, buffer[..total], info);
        }
        catch (UnauthorizedAccessException)
        {
            return (Outcome.AccessDenied, null, info);
        }
        catch (IOException)
        {
            return (Outcome.Unreadable, null, info);
        }
    }

    // FileInfo.Exists is also false when the system refuses to look (a folder owned by another user with mode 700, which
    // is what a different PUID/PGID of the updater leaves behind). Opening the file tells the two apart: "not found" is
    // missing, "access denied" is not.
    private Outcome ProbeMissing(string path)
    {
        if (System.IO.Directory.Exists(path)) return Outcome.Missing;   // a folder in the file's place is not an access problem
        try
        {
            using (OpenFile(path, ReadOptions())) { }
            return Outcome.Missing;   // it appeared a moment ago: the next read finds it
        }
        catch (UnauthorizedAccessException)
        {
            return Outcome.AccessDenied;
        }
        catch (IOException)
        {
            return Outcome.Missing;   // file or folder not found, the usual case
        }
    }

    // A file that cannot be used is reported once per state of the file, not at every poll of the UI.
    private void ReportBad(string file, string reason, FileInfo? info)
    {
        var signature = $"{reason}:{(info is { Exists: true } ? info.Length : -1)}:{(info is { Exists: true } ? info.LastWriteTimeUtc.Ticks : 0)}";
        lock (_reportedLock)
        {
            if (_reportedBad.TryGetValue(file, out var before) && before == signature) return;
            _reportedBad[file] = signature;
        }
        if (reason == nameof(Outcome.AccessDenied))
            logger.LogWarning(
                "Der Zugriff auf die Datei {File} im Update-Ordner {Folder} wird verweigert. Klarix und der Updater müssen mit derselben PUID und PGID laufen " +
                "(beide Werte kommen aus der .env); der Updater selbst kann dabei gesund sein.", file, Directory);
        else
            logger.LogWarning("Die Datei {File} im Update-Ordner wird nicht verwendet ({Reason}).", file, reason);
    }

    private void ClearBad(string file)
    {
        lock (_reportedLock) _reportedBad.Remove(file);
    }

    // ── Heartbeat ─────────────────────────────────────────────

    public UpdaterState ReadUpdater()
    {
        var (outcome, bytes, info) = ReadBounded(PathOf(UpdateProtocol.HeartbeatFileName), UpdateProtocol.MaxHeartbeatBytes);
        if (outcome == Outcome.Missing) { ClearBad(UpdateProtocol.HeartbeatFileName); return UpdaterState.Absent; }
        if (outcome != Outcome.Ok)
        {
            ReportBad(UpdateProtocol.HeartbeatFileName, outcome.ToString(), info);
            return outcome == Outcome.AccessDenied ? UpdaterState.Denied : UpdaterState.Absent;
        }

        var now = Now;
        var parsed = UpdateProtocol.ParseHeartbeat(bytes);
        if (parsed.IsValid)
        {
            ClearBad(UpdateProtocol.HeartbeatFileName);
            var hb = parsed.Value!;
            return UpdateProtocol.IsFresh(hb, now)
                ? new UpdaterState(true, hb.Version, true, hb.Ready, hb.Ready ? null : hb.NotReadyCode)
                : UpdaterState.Absent;
        }

        // Another protocol is not "no updater": it is one that must be updated first.
        if (parsed.Error!.Code == UpdateProtocol.ProtocolErrorCodes.ProtocolMismatch)
        {
            ClearBad(UpdateProtocol.HeartbeatFileName);
            if (UpdateProtocol.PeekHeartbeat(bytes) is { HeartbeatAt: { } at } peek && UpdateProtocol.IsFresh(at, now))
                return new UpdaterState(true, peek.Version, false, false, null);
            return UpdaterState.Absent;
        }

        ReportBad(UpdateProtocol.HeartbeatFileName, parsed.Error.ToString(), info);
        return UpdaterState.Absent;
    }

    // ── Status of the run ─────────────────────────────────────

    public UpdateRunStatus? ReadStatus()
    {
        var (outcome, bytes, info) = ReadBounded(PathOf(UpdateProtocol.StatusFileName), UpdateProtocol.MaxStatusBytes);
        if (outcome == Outcome.Missing) { ClearBad(UpdateProtocol.StatusFileName); return null; }
        if (outcome != Outcome.Ok)
        {
            ReportBad(UpdateProtocol.StatusFileName, outcome.ToString(), info);
            return null;
        }
        var parsed = UpdateProtocol.ParseStatus(bytes);
        if (!parsed.IsValid)
        {
            ReportBad(UpdateProtocol.StatusFileName, parsed.Error!.ToString(), info);
            return null;
        }
        ClearBad(UpdateProtocol.StatusFileName);
        return parsed.Value;
    }

    // ── The request ───────────────────────────────────────────

    // Null when there is no request.json; otherwise whatever lies there, blocking a new request either way.
    public PendingRequest? ReadPendingRequest()
    {
        var path = PathOf(UpdateProtocol.RequestFileName);
        var (outcome, bytes, info) = ReadBounded(path, UpdateProtocol.MaxRequestBytes);
        if (outcome == Outcome.Missing)
        {
            // A directory or another odd thing in the way of the file name also blocks the create-new write.
            if (System.IO.Directory.Exists(path)) return new PendingRequest(null, Now);
            ClearBad(UpdateProtocol.RequestFileName);
            return null;
        }
        if (outcome == Outcome.AccessDenied && !info.Exists)
        {
            // The system refuses even to look (the folder is closed to this user): no request of ours can be there, and the
            // heartbeat check names the cause. Treating it as a foreign request would block every install with "busy".
            ReportBad(UpdateProtocol.RequestFileName, outcome.ToString(), info);
            return null;
        }
        if (outcome == Outcome.Ok)
        {
            var parsed = UpdateProtocol.ParseRequest(bytes);
            if (parsed.IsValid) return new PendingRequest(parsed.Value, parsed.Value!.RequestedAt);
            ReportBad(UpdateProtocol.RequestFileName, parsed.Error!.ToString(), info);
        }
        else
            ReportBad(UpdateProtocol.RequestFileName, outcome.ToString(), info);
        return new PendingRequest(null, info.Exists ? DateTime.SpecifyKind(info.LastWriteTimeUtc, DateTimeKind.Utc) : Now);
    }

    public sealed class RequestExistsException(Exception? inner = null) : IOException("A request file is already there.", inner);

    // Create-new: an existing request.json is never replaced (RequestExistsException). The bytes are written to a
    // temp file of their own (mode 600 on Unix, flushed to disk) and then renamed; rename without replacing makes
    // the appearance of the file atomic for the updater.
    public void WriteRequest(UpdateRequest request)
    {
        var bytes = UpdateProtocol.Serialize(request);   // validates first and refuses to write a file the updater would turn away
        var target = PathOf(UpdateProtocol.RequestFileName);
        var temp = PathOf($"{UpdateProtocol.RequestFileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            // Mode 600: only the app's own user (the updater runs as the same user) can read the request. Windows has no such mode.
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var stream = new FileStream(temp, options))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            // A symlink or any other thing under the final name counts as "there": File.Move does not replace and
            // does not follow it.
            if (new FileInfo(target).LinkTarget is not null || System.IO.Directory.Exists(target)) throw new RequestExistsException();
            File.Move(temp, target, overwrite: false);
        }
        catch (IOException ex) when (File.Exists(target) || System.IO.Directory.Exists(target))
        {
            throw ex is RequestExistsException ? ex : new RequestExistsException(ex);
        }
        finally
        {
            try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* left over temp file, harmless */ }
        }
    }

    // The app withdraws a request nobody claimed. Missing is fine (the updater may have claimed it a moment ago).
    public bool TryRemoveRequest()
    {
        try
        {
            File.Delete(PathOf(UpdateProtocol.RequestFileName));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Die Update-Anfrage konnte nicht aus dem Update-Ordner entfernt werden.");
            return false;
        }
    }

    // ── Log of a run ──────────────────────────────────────────

    // The last MaxLogBytes of runs/<runId>.log as text, or null when there is none. The run id is checked against
    // the UUID pattern first, so it can never carry a path; a symlinked folder or file is not followed.
    public string? ReadRunLog(string runId)
    {
        if (!UpdateProtocol.IsRequestId(runId)) return null;
        try
        {
            var folder = new DirectoryInfo(PathOf(UpdateProtocol.RunsDirectoryName));
            if (folder.LinkTarget is not null || !folder.Exists) return null;
            var path = Path.Combine(folder.FullName, runId + ".log");
            var info = new FileInfo(path);
            if (info.LinkTarget is not null || !info.Exists) return null;

            using var stream = new FileStream(path, new FileStreamOptions
            {
                Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.ReadWrite | FileShare.Delete,
            });
            var length = stream.Length;
            var start = Math.Max(0, length - MaxLogBytes);
            stream.Seek(start, SeekOrigin.Begin);
            var buffer = new byte[length - start];
            var total = 0;
            int read;
            while (total < buffer.Length && (read = stream.Read(buffer, total, buffer.Length - total)) > 0) total += read;

            var text = Encoding.UTF8.GetString(buffer, 0, total);
            // A cut in the middle of a line: start at the next full one.
            if (start > 0 && text.IndexOf('\n') is var cut and >= 0) text = text[(cut + 1)..];
            return Printable(text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Das Protokoll des Update-Laufs {RunId} konnte nicht gelesen werden.", runId);
            return null;
        }
    }

    // Control characters other than line break and tab could do harm in a terminal the text is pasted into.
    private static string Printable(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
            sb.Append(char.IsControl(c) && c is not ('\n' or '\r' or '\t') ? '?' : c);
        return sb.ToString();
    }
}

// What POST /api/updates/install needs from the caller.
public sealed record UpdateInstallInput(string TargetVersion, bool ConfirmRunningWork);

// `Error` is the refusal (the install checks, or 500 when the request cannot be handed over); `ErrorId`
// and `Exception` belong to the 500, where the id is part of the message and the exception only goes to the log.
public sealed record UpdateInstallResult(string? RunId, AppError? Error, string? ErrorId = null, Exception? Exception = null);

// POST /api/updates/install: the checks in their fixed order, the activity-log row,
// then the request file. Everything that comes from the client (the target version) was already validated for its
// shape by the controller; here it is compared with what the server itself found out.
public sealed class UpdateInstallService(
    UpdateCheckService checks,
    UpdateExchange exchange,
    UpdateRunLogService runs,
    SyncStateService syncs,
    ActivityLogService activity,
    VersionService version,
    ILogger<UpdateInstallService> logger)
{
    public async Task<UpdateInstallResult> RequestAsync(UpdateInstallInput input, int userId, string userName)
    {
        // A request nobody claimed for 60 seconds is taken back first (it takes the gate itself), so it does not block
        // this attempt. Then one request at a time.
        await runs.ExpireUnclaimedAsync();
        await exchange.Gate.WaitAsync();
        try
        {
            // 3. the platform
            if (checks.Platform != UpdateCheckService.PlatformDocker || version.IsDev)
                return Refuse(ErrorCodes.UpdatePlatformManual, Messages.Update.PlatformManual);

            // 4. the updater: alive, then the right protocol, then ready
            var updater = runs.GetUpdater();
            // The folder is closed to the app's user: the updater may be healthy, so "no sign of life" would send the admin the wrong way.
            if (updater.AccessDenied)
                return Refuse(ErrorCodes.UpdateUpdaterUnavailable, Messages.Update.UpdaterFolderDenied);
            if (!updater.Present)
                return Refuse(ErrorCodes.UpdateUpdaterUnavailable, Messages.Update.UpdaterNoHeartbeat);
            if (!updater.ProtocolOk)
                return Refuse(ErrorCodes.UpdateUpdaterOutdated,
                    Messages.Update.UpdaterOutdated.With(updater.Version is { } v ? v : Messages.Update.UpdaterVersionUnknown));
            if (!updater.Ready)
                return Refuse(ErrorCodes.UpdateUpdaterUnavailable, Messages.Update.UpdaterNotReady.With(
                    // The heartbeat carries only the code, no params: the code itself stands where the text would name a detail.
                    updater.NotReadyCode is { } code ? Messages.Update.ForUpdaterError(code, [code]) : Messages.Update.NotReadyUnknown));

            // 5. 6. the offer the server itself found out (never one the client names)
            var offer = checks.CurrentOffer();
            if (offer is null)
                return Refuse(ErrorCodes.UpdateNotAvailable, Messages.Update.NotAvailable);
            if (!string.Equals(offer.Version, input.TargetVersion, StringComparison.Ordinal))
                return Refuse(ErrorCodes.UpdateTargetMismatch, Messages.Update.TargetMismatch.With(input.TargetVersion, offer.Version));

            // 7. no run active and no request waiting
            if (runs.IsBusy())
                return Refuse(ErrorCodes.UpdateBusy, Messages.Update.Busy);

            // 8. a bank sync would be cut off
            var running = syncs.CountActive();
            if (running > 0 && !input.ConfirmRunningWork)
                return Refuse(ErrorCodes.UpdateRunningWork,
                    running == 1 ? Messages.Update.RunningWorkOne : Messages.Update.RunningWorkMany.With(running));

            // 9. the request: audit row first (so it is inside the dump of the run and survives a rollback), then the file
            var request = new UpdateRequest(
                UpdateProtocol.Version,
                UpdateProtocol.NewRequestId(),
                UpdateProtocol.UpdateAction,
                version.EntryVersion,
                offer.Version,
                offer.Channel,
                exchange.Now,
                new UpdateRequester(userId, UpdateProtocol.SanitizeUserName(userName)));

            await activity.LogAsync(userId, userName, LogActions.UpdateRequested, LogCategories.Admin,
                detail: $"{request.FromVersion} → {request.TargetVersion} (Kanal {request.TargetChannel})");
            try
            {
                await runs.RememberRequesterAsync(request);
                exchange.WriteRequest(request);
            }
            catch (UpdateExchange.RequestExistsException)
            {
                // Somebody else's file appeared between the check and the write.
                await activity.LogAsync(userId, userName, LogActions.UpdateFailed, LogCategories.Error,
                    detail: "update.busy, nichts verändert");
                return Refuse(ErrorCodes.UpdateBusy, Messages.Update.Busy);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or DbUpdateException or InvalidOperationException)
            {
                var errorId = ApiError.NewErrorId();
                logger.LogError(ex, "Fehler-ID {ErrorId}: Die Update-Anfrage konnte nicht an den Updater übergeben werden.", errorId);
                await activity.LogAsync(userId, userName, LogActions.UpdateFailed, LogCategories.Error,
                    detail: $"{ErrorCodes.UpdateRequestFailed}, nichts verändert");
                return new UpdateInstallResult(null,
                    new AppError(ErrorCodes.UpdateRequestFailed, Messages.Update.RequestFailed.With(errorId), StatusCodes.Status500InternalServerError),
                    errorId, ex);
            }

            runs.RememberRequest(request);
            return new UpdateInstallResult(request.Id, null);
        }
        finally
        {
            exchange.Gate.Release();
        }
    }

    private static UpdateInstallResult Refuse(string code, Msg message) =>
        new(null, new AppError(code, message, StatusCodes.Status409Conflict));
}
