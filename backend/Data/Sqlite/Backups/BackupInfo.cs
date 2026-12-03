namespace Klarix.Api.Data.Sqlite.Backups;

/// <summary>One backup file in the backup folder.</summary>
public sealed record BackupInfo(string Path, BackupKind Kind, DateTime CreatedAt, long SizeBytes)
{
    public string FileName => System.IO.Path.GetFileName(Path);
}

/// <summary>
/// The in-process backup of the database: what the admin page, the schedule and the Windows program (before an update, on
/// request) call. Every backup is a verified copy made with SQLite's backup API while the app keeps running.
/// </summary>
public interface IDatabaseBackup
{
    /// <summary>The backup root (BACKUP_PATH, default &lt;DATA_PATH&gt;/backups).</summary>
    string Folder { get; }

    /// <summary>
    /// Writes a verified backup into the "manual" folder (never deleted automatically). <paramref name="reason"/> is a short
    /// label ("manual", "before-update"); letters, digits and "-" survive, it becomes part of the file name. Throws
    /// <see cref="BackupException"/> (backup.busy, backup.disk_space, backup.failed).
    /// </summary>
    Task<BackupInfo> CreateAsync(string reason, CancellationToken cancellationToken = default);

    /// <summary>All backups of all kinds, newest first.</summary>
    IReadOnlyList<BackupInfo> List();
}
