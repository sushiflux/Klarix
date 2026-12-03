using Klarix.Api.Data.Sqlite;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Tests.Sqlite;
using Klarix.Api.Tests.Support;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Klarix.Api.Tests.Backups;

// A data folder with a real, migrated klarix.db (made by the real start sequence), a backup service on a clock the test
// controls, and every log line captured. Invented data only.
// A fake clock that counts the timers that were set on it: a test advances time only once the code under test is waiting.
public sealed class CountingFakeTime(DateTimeOffset start) : FakeTimeProvider(start)
{
    private int _timers;

    public int TimersCreated => Volatile.Read(ref _timers);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        // Counted only once the timer is registered in the fake clock. A test that waits for the count and then advances time
        // must not be able to get in between: a timer registered after the advance is due relative to the new time and never
        // fires within the test.
        Interlocked.Increment(ref _timers);
        return timer;
    }

    public Task WaitForTimerAsync(int count) => BackupKit.WaitForAsync(() => TimersCreated >= count, $"timer number {count} to be set");
}

public sealed class BackupKit : IDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    private readonly TempDir _dir = new();
    private readonly ILoggerFactory _loggers;

    public BackupKit(BackupOptions? options = null, string? backupRoot = null)
    {
        DatabaseHarness.Prepare(_dir.Path);
        Location = new DatabaseLocation(_dir.Path, backupRoot);
        Time = new CountingFakeTime(Start);
        _loggers = LoggerFactory.Create(b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(Log));
        Options = options ?? BackupOptions.Defaults;
        Service = new DatabaseBackupService(Location, Options, Time, _loggers.CreateLogger<DatabaseBackupService>());
    }

    public string DataRoot => _dir.Path;
    public DatabaseLocation Location { get; }
    public CountingFakeTime Time { get; }
    public ListLoggerProvider Log { get; } = new();
    public BackupOptions Options { get; }
    public DatabaseBackupService Service { get; }
    public string DbFile => Location.FilePath;

    public string Folder(BackupKind kind) => kind.Folder(Location.BackupRoot);

    public string[] Files(BackupKind kind) =>
        Directory.Exists(Folder(kind))
            ? Directory.GetFiles(Folder(kind), "*.db").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).ToArray()
            : [];

    public ILogger<T> Logger<T>() => _loggers.CreateLogger<T>();

    // Changes what the database holds (a new row), so the next automatic backup is kept.
    public void Change(string key = "test.change", string? value = null) =>
        DatabaseHarness.Sql(DbFile, "INSERT OR REPLACE INTO \"SystemSettings\" (\"Key\", \"Value\") VALUES ($k, $v);",
            ("$k", key), ("$v", value ?? Guid.NewGuid().ToString("N")));

    public static object? Sql(string file, string sql, params (string Name, object Value)[] parameters) =>
        DatabaseHarness.Sql(file, sql, parameters);

    public void Dispose()
    {
        _loggers.Dispose();
        SqliteConnections.ClearPool(DbFile);
        _dir.Dispose();
    }

    // Polls until the condition holds (timers of the fake clock complete on another thread).
    public static async Task WaitForAsync(Func<bool> condition, string what, int seconds = 30)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (!condition())
        {
            if (DateTime.UtcNow > until) Assert.Fail($"Timed out waiting for: {what}");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }
}
