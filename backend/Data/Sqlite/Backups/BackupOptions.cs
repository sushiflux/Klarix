using System.Globalization;

namespace Klarix.Api.Data.Sqlite.Backups;

/// <summary>Schedule and keep rules.</summary>
public sealed record BackupOptions(int IntervalHours, int KeepRecent, int KeepDailyDays, int KeepBeforeMigration)
{
    public const string IntervalVariable = "BACKUP_INTERVAL_HOURS";
    public const string KeepRecentVariable = "BACKUP_KEEP_RECENT";
    public const string KeepDailyDaysVariable = "BACKUP_KEEP_DAILY_DAYS";

    public const int DefaultIntervalHours = 6;
    public const int DefaultKeepRecent = 20;
    public const int DefaultKeepDailyDays = 60;
    public const int DefaultKeepBeforeMigration = 10;

    // Upper bounds only keep absurd values (and a delay longer than the timer can wait) out; the defaults are far below.
    private const int MaxIntervalHours = 24 * 30;
    private const int MaxKeepRecent = 1000;
    private const int MaxKeepDailyDays = 3650;

    /// <summary>The time between the start and the first automatic backup.</summary>
    public static readonly TimeSpan FirstBackupDelay = TimeSpan.FromMinutes(2);

    public static BackupOptions Defaults { get; } = new(DefaultIntervalHours, DefaultKeepRecent, DefaultKeepDailyDays, DefaultKeepBeforeMigration);

    /// <summary>German operator lines about values that were not usable (the default is used instead); empty when all is fine.</summary>
    public IReadOnlyList<string> Problems { get; init; } = [];

    public TimeSpan Interval => TimeSpan.FromHours(IntervalHours);

    public static BackupOptions From(IConfiguration configuration)
    {
        var problems = new List<string>();
        var options = new BackupOptions(
            Read(configuration, IntervalVariable, DefaultIntervalHours, MaxIntervalHours, problems),
            Read(configuration, KeepRecentVariable, DefaultKeepRecent, MaxKeepRecent, problems),
            Read(configuration, KeepDailyDaysVariable, DefaultKeepDailyDays, MaxKeepDailyDays, problems),
            DefaultKeepBeforeMigration);
        return options with { Problems = problems };
    }

    private static int Read(IConfiguration configuration, string name, int fallback, int max, List<string> problems)
    {
        var text = configuration[name]?.Trim();
        if (string.IsNullOrEmpty(text)) return fallback;
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value >= 1 && value <= max) return value;
        problems.Add($"{name}={text} ist ungültig (erlaubt: ganze Zahl von 1 bis {max}); es gilt der Standard {fallback}.");
        return fallback;
    }
}
