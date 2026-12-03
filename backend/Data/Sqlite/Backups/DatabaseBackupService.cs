using System.Text.RegularExpressions;
using Klarix.Api.Localization;
using Klarix.Api.Security;

namespace Klarix.Api.Data.Sqlite.Backups;

/// <summary>What one automatic run did.</summary>
public enum AutomaticBackupResult
{
    /// <summary>A new backup was made and kept.</summary>
    Kept,
    /// <summary>The content did not change since the last kept backup; the copy was thrown away.</summary>
    Unchanged,
    /// <summary>Another backup was running; nothing was done.</summary>
    Busy,
    /// <summary>It failed (warning in the log, <see cref="DatabaseBackupService.LastError"/> set); the database is untouched.</summary>
    Failed,
}

// The backups of the running app: the scheduled ones with their keep rules, the manual ones, the
// listing for the admin page, and the in-process call the Windows program uses. The copy itself is SqliteBackup; this
// class decides when a copy is made, where it goes, whether it is kept and what is deleted. Log lines are German.
public sealed partial class DatabaseBackupService : IDatabaseBackup
{
    private const string LastContentFile = ".last-content";

    private readonly DatabaseLocation _location;
    private readonly BackupOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<DatabaseBackupService> _log;
    private readonly Lock _gate = new();
    private BackupFailure? _lastError;

    public DatabaseBackupService(DatabaseLocation location, BackupOptions options, TimeProvider time, ILogger<DatabaseBackupService> log)
    {
        _location = location;
        _options = options;
        _time = time;
        _log = log;
        foreach (var problem in options.Problems) _log.LogWarning("{Problem}", problem);
    }

    public string Folder => _location.BackupRoot;

    public BackupOptions Options => _options;

    /// <summary>The last automatic backup that failed and was not followed by a successful one; null when unknown (also after a restart).</summary>
    public BackupFailure? LastError
    {
        get { lock (_gate) return _lastError; }
    }

    private void SetLastError(BackupFailure? failure)
    {
        lock (_gate) _lastError = failure;
    }

    private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    // ── Listing ──────────────────────────────────────────────

    public IReadOnlyList<BackupInfo> List() =>
        BackupKinds.All.SelectMany(kind => BackupFiles.Enumerate(_location.BackupRoot, kind))
            .OrderByDescending(b => b.CreatedAt)
            .ThenByDescending(b => b.FileName, StringComparer.Ordinal)
            .ToList();

    // ── Manual backup (admin page, in-process callers) ───────

    public async Task<BackupInfo> CreateAsync(string reason, CancellationToken cancellationToken = default)
    {
        try
        {
            var label = Label(reason);
            var folder = BackupKind.Manual.Folder(_location.BackupRoot);
            var now = WholeSeconds(UtcNow);
            var target = Unique(folder, label.Length == 0 || label == "manual" ? "klarix-manual" : $"klarix-manual-{label}", now);

            var file = await SqliteBackup.CreateVerifiedAsync(_location.FilePath, target, cancellationToken);
            _log.LogInformation("Sicherung angelegt und geprüft: {File} ({Megabytes} MB).", file.Path, BackupFiles.Megabytes(file.SizeBytes));
            return new BackupInfo(file.Path, BackupKind.Manual, now, file.SizeBytes);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var failure = BackupErrors.Wrap(ex);
            _log.LogWarning("Sicherung fehlgeschlagen: {Cause}. Die Datenbank ist unverändert.", failure.Message);
            throw failure;
        }
    }

    // The times in file names have a resolution of one second; the listing reports the same value.
    private static DateTime WholeSeconds(DateTime utc) => new(utc.Ticks - utc.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);

    // Only letters, digits and "-" in a name given by a caller; everything else becomes "-".
    private static string Label(string? reason)
    {
        var text = NotLabelCharacters().Replace((reason ?? "").Trim().ToLowerInvariant(), "-").Trim('-');
        return text.Length > 40 ? text[..40].Trim('-') : text;
    }

    [GeneratedRegex("[^a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex NotLabelCharacters();

    // klarix-<name>-<time>.db; a second backup within the same second gets "-2", "-3" ... instead of failing.
    private static string Unique(string folder, string prefix, DateTime utc)
    {
        var stamp = BackupKinds.Stamp(utc);
        var path = Path.Combine(folder, $"{prefix}-{stamp}.db");
        for (var n = 2; File.Exists(path); n++) path = Path.Combine(folder, $"{prefix}-{stamp}-{n}.db");
        return path;
    }

    // ── Automatic backup ─────────────────────────────────────

    /// <summary>
    /// One scheduled backup: a verified copy in auto/recent, kept only when the content differs from the last kept one
    /// (otherwise thrown away), plus the daily copy and the keep rules. Never throws (except for cancellation): a failure is a
    /// warning and <see cref="LastError"/>, the app goes on.
    /// </summary>
    public async Task<AutomaticBackupResult> RunAutomaticAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var folder = BackupKind.Auto.Folder(_location.BackupRoot);
            var now = WholeSeconds(UtcNow);
            var target = Unique(folder, "klarix", now);
            var file = await SqliteBackup.CreateVerifiedAsync(_location.FilePath, target, cancellationToken);

            try
            {
                var content = await ContentChecksum.ComputeAsync(file.Path, cancellationToken);
                if (await IsUnchangedAsync(content, cancellationToken))
                {
                    BackupRetention.Delete(file.Path);
                    _log.LogInformation("Keine Änderung seit der letzten Sicherung - übersprungen.");
                    SetLastError(null);
                    return AutomaticBackupResult.Unchanged;
                }
                await SecureFiles.WriteAtomicAsync(Path.Combine(Path.GetDirectoryName(folder)!, LastContentFile),
                    $"{content} {file.FileName}\n", cancellationToken);
            }
            catch
            {
                // Nothing half-done stays: a copy whose content could not be judged is not kept.
                BackupRetention.Delete(file.Path);
                throw;
            }

            _log.LogInformation("Sicherung angelegt und geprüft: {File} ({Megabytes} MB).", file.Path, BackupFiles.Megabytes(file.SizeBytes));
            await CopyDailyAsync(file, now, cancellationToken);
            SetLastError(null);
            ApplyRetention();
            return AutomaticBackupResult.Kept;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (BackupException ex) when (ex.Code == ErrorCodes.BackupBusy)
        {
            _log.LogInformation("Automatische Sicherung übersprungen: Es läuft bereits eine Sicherung.");
            return AutomaticBackupResult.Busy;
        }
        catch (Exception ex)
        {
            var failure = BackupErrors.Wrap(ex);
            _log.LogWarning("Sicherung fehlgeschlagen: {Cause}. Die Datenbank ist unverändert.", failure.Message);
            SetLastError(new BackupFailure(failure.Code, failure.UserMessage, UtcNow));
            return AutomaticBackupResult.Failed;
        }
    }

    // The last kept automatic backup counts only while its file still exists: if somebody emptied the folder, the next run
    // keeps a backup even though the content is the same.
    private async Task<bool> IsUnchangedAsync(string content, CancellationToken cancellationToken)
    {
        var marker = Path.Combine(_location.BackupRoot, BackupKinds.AutoFolder, LastContentFile);
        if (!File.Exists(marker)) return false;
        string text;
        try { text = (await File.ReadAllTextAsync(marker, cancellationToken)).Trim(); }
        catch (IOException) { return false; }
        var parts = text.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2 && parts[0] == content &&
               File.Exists(Path.Combine(BackupKind.Auto.Folder(_location.BackupRoot), parts[1]));
    }

    // The first kept automatic backup of a UTC day is copied to auto/daily; the daily copies are what reaches back 60 days.
    private async Task CopyDailyAsync(BackupFile file, DateTime created, CancellationToken cancellationToken)
    {
        var day = created.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        var folder = BackupKind.Daily.Folder(_location.BackupRoot);
        var target = Path.Combine(folder, $"klarix-{day}.db");
        if (File.Exists(target)) return;

        SecureFiles.CreateFolder(folder);
        var temp = target + ".tmp";
        try
        {
            SecureFiles.DeleteExisting(temp);
            File.Copy(file.Path, temp);
            File.SetLastWriteTimeUtc(temp, created);
            File.Move(temp, target);
            await SecureFiles.WriteAtomicAsync(target + ".sha256", $"{file.Sha256}  {Path.GetFileName(target)}\n", cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The daily copy is a convenience on top of a backup that is already safe: a warning, no failure.
            SecureFiles.DeleteExisting(temp);
            _log.LogWarning("Die Tageskopie {File} konnte nicht angelegt werden: {Cause}.", target, ex.Message);
        }
    }

    // ── Keep rules ───────────────────────────────────────────

    /// <summary>Applies the keep rules to every folder; returns the number of backups removed.</summary>
    public int ApplyRetention()
    {
        try
        {
            var removed = BackupRetention.Apply(_location.BackupRoot, _options, UtcNow);
            if (removed.Count > 0)
                _log.LogInformation("Alte Sicherungen entfernt: {Count} ({Files}).", removed.Count, string.Join(", ", removed));
            return removed.Count;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning("Alte Sicherungen konnten nicht aufgeräumt werden: {Cause}.", ex.Message);
            return 0;
        }
    }
}
