using System.Globalization;

namespace Klarix.Api.Data.Sqlite.Backups;

// What is kept: the newest N automatic backups, the daily copies of the last D days, the newest 10
// backups before a migration. Manual and before-restore backups are never touched: they were made on purpose.
public static class BackupRetention
{
    // A leftover ".tmp" (a copy that was cut off by a crash) is removed once it is old enough that no backup can still be
    // writing it.
    private static readonly TimeSpan StaleTemp = TimeSpan.FromDays(1);

    /// <summary>Applies the keep rules; returns the names of the removed backups (their .sha256 files go with them).</summary>
    public static List<string> Apply(string backupRoot, BackupOptions options, DateTime utcNow)
    {
        var removed = new List<string>();

        var recent = BackupFiles.Enumerate(backupRoot, BackupKind.Auto);
        foreach (var old in recent.Skip(options.KeepRecent))
            if (Delete(old.Path)) removed.Add(old.FileName);

        var cutoff = utcNow.Date.AddDays(-options.KeepDailyDays);
        foreach (var daily in BackupFiles.Enumerate(backupRoot, BackupKind.Daily))
            if (BackupKinds.DayOf(daily.FileName) is { } day && day < cutoff && Delete(daily.Path))
                removed.Add(daily.FileName);

        foreach (var old in BackupFiles.Enumerate(backupRoot, BackupKind.BeforeMigration).Skip(options.KeepBeforeMigration))
            if (Delete(old.Path)) removed.Add(old.FileName);

        foreach (var kind in BackupKinds.All) RemoveStaleTemp(kind.Folder(backupRoot), utcNow);
        return removed;
    }

    /// <summary>Deletes a backup and its checksum file; false when it could not be deleted (it is tried again next time).</summary>
    public static bool Delete(string path)
    {
        try
        {
            File.Delete(path);
            File.Delete(path + ".sha256");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void RemoveStaleTemp(string folder, DateTime utcNow)
    {
        if (!Directory.Exists(folder)) return;
        try
        {
            foreach (var temp in Directory.EnumerateFiles(folder, "*.tmp"))
                if (utcNow - File.GetLastWriteTimeUtc(temp) > StaleTemp) File.Delete(temp);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // best effort
        }
    }
}

public static class BackupFiles
{
    /// <summary>The backups of one kind, newest first (by the time in the name; by modification time when the name has none).</summary>
    public static List<BackupInfo> Enumerate(string backupRoot, BackupKind kind)
    {
        var folder = kind.Folder(backupRoot);
        if (!Directory.Exists(folder)) return [];

        var list = new List<BackupInfo>();
        try
        {
            foreach (var path in Directory.EnumerateFiles(folder, "klarix-*.db"))
            {
                var info = new FileInfo(path);
                if (!info.Exists) continue;   // removed while listing
                var created = BackupKinds.StampOf(info.Name) ?? info.LastWriteTimeUtc;
                list.Add(new BackupInfo(path, kind, DateTime.SpecifyKind(created, DateTimeKind.Utc), info.Length));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // an unreadable folder lists what it could
        }
        return list.OrderByDescending(b => b.CreatedAt).ThenByDescending(b => b.FileName, StringComparer.Ordinal).ToList();
    }

    public static string Megabytes(long bytes) =>
        Math.Round(bytes / 1024d / 1024d, 1).ToString("0.#", CultureInfo.InvariantCulture);
}
