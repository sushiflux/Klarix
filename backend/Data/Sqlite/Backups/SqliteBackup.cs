using System.Collections.Concurrent;
using System.Security.Cryptography;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Microsoft.Data.Sqlite;

namespace Klarix.Api.Data.Sqlite.Backups;

/// <summary>A backup that was written, verified and renamed into place, with its "sha256sum" file next to it.</summary>
public sealed record BackupFile(string Path, long SizeBytes, DateTime CreatedAtUtc, string Sha256)
{
    public string FileName => System.IO.Path.GetFileName(Path);
}

/// <summary>
/// A backup could not be made. <see cref="Code"/> is one of the backup.* error codes, <see cref="UserMessage"/> the text for
/// the API, the exception message the German cause for the operator log ("Sicherung fehlgeschlagen: &lt;Ursache&gt;").
/// </summary>
public sealed class BackupException(string code, Msg userMessage, string cause, Exception? inner = null) : Exception(cause, inner)
{
    public string Code { get; } = code;
    public Msg UserMessage { get; } = userMessage;
}

/// <summary>Test seams of <see cref="SqliteBackup"/>; never set in production.</summary>
public sealed class SqliteBackupHooks
{
    /// <summary>Runs on the temporary copy before it is verified (e.g. to damage it).</summary>
    public Func<string, Task>? AfterCopy { get; init; }
}

// Copies the live database with SQLite's online backup API: a consistent snapshot that includes what is still in the
// write-ahead log, taken while the app keeps running. Never copy klarix.db as a file while it is open (the -wal part would be
// missing or torn). Every copy is checked before it counts, and nothing half-done is kept.
public static class SqliteBackup
{
    // Free space needed besides the database and its write-ahead log.
    public const long ReserveBytes = 10L * 1024 * 1024;

    // At most one backup of the same database at a time (per source file, so separate apps in one process do not block each
    // other).
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.Ordinal);

    public static Task<BackupFile> CreateVerifiedAsync(string sourcePath, string targetPath, CancellationToken cancellationToken = default) =>
        CreateVerifiedAsync(sourcePath, targetPath, hooks: null, cancellationToken);

    /// <summary>
    /// Writes a verified copy of <paramref name="sourcePath"/> to <paramref name="targetPath"/> (the folder is created).
    /// Throws <see cref="BackupException"/> with backup.busy, backup.disk_space or backup.failed.
    /// </summary>
    public static async Task<BackupFile> CreateVerifiedAsync(string sourcePath, string targetPath, SqliteBackupHooks? hooks,
        CancellationToken cancellationToken = default)
    {
        sourcePath = Path.GetFullPath(sourcePath);
        targetPath = Path.GetFullPath(targetPath);
        var gate = Gates.GetOrAdd(sourcePath, _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(TimeSpan.Zero, cancellationToken))
            throw new BackupException(ErrorCodes.BackupBusy, Messages.Backups.Busy, "Es läuft bereits eine Sicherung");
        try
        {
            return await CreateAsync(sourcePath, targetPath, hooks, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private static async Task<BackupFile> CreateAsync(string sourcePath, string targetPath, SqliteBackupHooks? hooks, CancellationToken cancellationToken)
    {
        if (!File.Exists(sourcePath))
            throw Failed($"die Datenbankdatei {sourcePath} fehlt");
        if (File.Exists(targetPath))
            throw Failed($"die Datei {targetPath} gibt es schon");

        var folder = Path.GetDirectoryName(targetPath)!;
        try { SecureFiles.CreateFolder(folder); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Failed($"der Ordner {folder} kann nicht angelegt werden ({ex.Message})", ex);
        }
        CheckSpace(sourcePath, folder);

        var temp = targetPath + ".tmp";
        try
        {
            SecureFiles.DeleteExisting(temp, temp + "-journal", temp + "-wal", temp + "-shm");
            SecureFiles.CreateEmpty(temp);   // mode 600 before SQLite writes anything into it

            await using (var source = await SqliteConnections.OpenMaintenanceAsync(sourcePath, SqliteOpenMode.ReadWrite, cancellationToken))
            await using (var destination = new SqliteConnection(SqliteConnections.Maintenance(temp, SqliteOpenMode.ReadWrite)))
            {
                await destination.OpenAsync(cancellationToken);
                source.BackupDatabase(destination);
                // A backup is one self-contained file: no write-ahead log next to it. The next start sets WAL again.
                await SqliteConnections.ScalarTextAsync(destination, "PRAGMA journal_mode=DELETE;", cancellationToken);
            }

            if (hooks?.AfterCopy is { } afterCopy) await afterCopy(temp);

            await VerifyAsync(temp, cancellationToken);
            SecureFiles.FlushToDisk(temp);
            File.Move(temp, targetPath, overwrite: false);
        }
        catch (Exception ex)
        {
            TryDelete(temp, temp + "-journal", temp + "-wal", temp + "-shm");
            if (ex is BackupException or OperationCanceledException) throw;
            throw Failed(ex.Message, ex);
        }

        var hash = await Sha256Async(targetPath, cancellationToken);
        await SecureFiles.WriteAtomicAsync(targetPath + ".sha256", $"{hash}  {Path.GetFileName(targetPath)}\n", cancellationToken);
        return new BackupFile(targetPath, new FileInfo(targetPath).Length, DateTime.UtcNow, hash);
    }

    /// <summary>
    /// Checks a database file the way every backup is checked: integrity_check says exactly "ok", foreign_key_check finds
    /// nothing, and the migration history is readable. Throws <see cref="BackupException"/> (backup.failed) otherwise.
    /// </summary>
    public static async Task VerifyAsync(string path, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(SqliteConnections.Maintenance(path, SqliteOpenMode.ReadWrite));
        try
        {
            await connection.OpenAsync(cancellationToken);
            // The file may be one to restore (untrusted): functions with side effects in its schema (index expressions,
            // CHECK constraints) must not run while it is checked. Klarix's own schema uses no functions.
            await SqliteConnections.ScalarTextAsync(connection, "PRAGMA trusted_schema=OFF;", cancellationToken);
            var integrity = await SqliteConnections.RowsAsync(connection, "PRAGMA integrity_check;", cancellationToken);
            if (integrity is not ["ok"])
                throw Failed($"die Kopie hat die Prüfung nicht bestanden (integrity_check: {integrity.FirstOrDefault() ?? "keine Antwort"})");
            var foreignKeys = await SqliteConnections.RowsAsync(connection, "PRAGMA foreign_key_check;", cancellationToken);
            if (foreignKeys.Count > 0)
                throw Failed($"die Kopie hat die Prüfung nicht bestanden (foreign_key_check: {foreignKeys.Count} Verstöße)");
            await SqliteConnections.ScalarTextAsync(connection, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\";", cancellationToken);
        }
        catch (SqliteException ex)
        {
            throw Failed($"die Kopie ist nicht lesbar ({ex.Message})", ex);
        }
        finally
        {
            await connection.CloseAsync();
        }
    }

    public static async Task<string> Sha256Async(string path, CancellationToken cancellationToken = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
    }

    private static void CheckSpace(string sourcePath, string folder)
    {
        var needed = Size(sourcePath) + Size(sourcePath + "-wal") + ReserveBytes;
        long free;
        try
        {
            free = new DriveInfo(folder).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return;   // not measurable: try anyway, a full disk then fails the copy itself (backup.failed)
        }
        if (free >= needed) return;
        var neededMb = Megabytes(needed);
        var freeMb = free / (1024 * 1024);
        throw new BackupException(ErrorCodes.BackupDiskSpace, Messages.Backups.DiskSpace.With(folder, neededMb, freeMb),
            $"zu wenig Platz in {folder}: {neededMb} MB nötig, {freeMb} MB frei");
    }

    private static long Size(string path) => File.Exists(path) ? new FileInfo(path).Length : 0;

    // Rounded up, so "1 MB needed" never shows for a requirement of 1.2 MB.
    private static long Megabytes(long bytes) => (bytes + 1024 * 1024 - 1) / (1024 * 1024);

    private static BackupException Failed(string cause, Exception? inner = null)
    {
        var errorId = ApiError.NewErrorId();
        return new BackupException(ErrorCodes.BackupFailed, Messages.Backups.Failed.With(errorId), $"{cause} (Fehler-ID {errorId})", inner);
    }

    private static void TryDelete(params string[] paths)
    {
        foreach (var path in paths)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { /* best effort; the next attempt deletes it first */ }
            catch (UnauthorizedAccessException) { /* best effort */ }
        }
    }
}
