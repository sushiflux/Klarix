using System.Globalization;
using System.Text.RegularExpressions;

namespace Klarix.Api.Data.Sqlite.Backups;

/// <summary>The five kinds of backup; each lives in its own folder under the backup root.</summary>
public enum BackupKind
{
    /// <summary>Scheduled backup, auto/recent.</summary>
    Auto,
    /// <summary>Copy of the first kept automatic backup of a UTC day, auto/daily.</summary>
    Daily,
    /// <summary>Taken before pending migrations (by DatabaseStartup), before-migration.</summary>
    BeforeMigration,
    /// <summary>Made on request (admin page, or the program itself through IDatabaseBackup), manual; never deleted automatically.</summary>
    Manual,
    /// <summary>The state that a restore replaced, before-restore; never deleted automatically.</summary>
    BeforeRestore,
}

public static partial class BackupKinds
{
    public const string AutoFolder = "auto";
    public const string RecentFolder = "recent";
    public const string DailyFolder = "daily";
    public const string ManualFolder = "manual";
    public const string BeforeRestoreFolder = "before-restore";

    public static readonly BackupKind[] All = Enum.GetValues<BackupKind>();

    /// <summary>The name of the kind in the API ("auto", "daily", "before-migration", "manual", "before-restore").</summary>
    public static string Name(this BackupKind kind) => kind switch
    {
        BackupKind.Auto => "auto",
        BackupKind.Daily => "daily",
        BackupKind.BeforeMigration => DatabaseStartup.BeforeMigrationFolder,
        BackupKind.Manual => ManualFolder,
        BackupKind.BeforeRestore => BeforeRestoreFolder,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string Folder(this BackupKind kind, string backupRoot) => kind switch
    {
        BackupKind.Auto => Path.Combine(backupRoot, AutoFolder, RecentFolder),
        BackupKind.Daily => Path.Combine(backupRoot, AutoFolder, DailyFolder),
        BackupKind.BeforeMigration => Path.Combine(backupRoot, DatabaseStartup.BeforeMigrationFolder),
        BackupKind.Manual => Path.Combine(backupRoot, ManualFolder),
        BackupKind.BeforeRestore => Path.Combine(backupRoot, BeforeRestoreFolder),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public const string TimestampFormat = "yyyyMMdd-HHmmss";

    public static string Stamp(DateTime utc) => utc.ToString(TimestampFormat, CultureInfo.InvariantCulture);

    // "...-20261205-100512.db" or, when two backups fall into the same second, "...-20261205-100512-2.db".
    [GeneratedRegex(@"(?<stamp>\d{8}-\d{6})(?:-\d+)?\.db$", RegexOptions.CultureInvariant)]
    private static partial Regex StampInName();

    // "klarix-20261205.db": the copy of one day.
    [GeneratedRegex(@"^klarix-(?<day>\d{8})\.db$", RegexOptions.CultureInvariant)]
    private static partial Regex DayName();

    /// <summary>The time written into a backup's file name, or null when the name carries none (the daily copies).</summary>
    public static DateTime? StampOf(string fileName) =>
        StampInName().Match(fileName) is { Success: true } m &&
        DateTime.TryParseExact(m.Groups["stamp"].Value, TimestampFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc)
            ? utc
            : null;

    /// <summary>The UTC day of a daily copy ("klarix-20261205.db"), or null for any other name.</summary>
    public static DateTime? DayOf(string fileName) =>
        DayName().Match(fileName) is { Success: true } m &&
        DateTime.TryParseExact(m.Groups["day"].Value, "yyyyMMdd", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var day)
            ? day
            : null;
}
