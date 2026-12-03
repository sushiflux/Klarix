using Klarix.Api.Data.Sqlite;
using Klarix.Api.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Klarix.Api.Tests.Sqlite;

// Starts that follow an interrupted start: the lock EF Core leaves in the file when a migration is cut off, and the copies
// before a migration that a start which fails again and again leaves behind.
public class StartupRobustnessTests
{
    private static string FileIn(TempDir dir) => Path.Combine(dir.Path, DatabaseLocation.FileName);

    [Fact]
    public async Task A_migration_lock_left_by_a_cut_off_migration_is_cleared_and_the_start_goes_on()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        // What EF Core's SQLite migrator leaves behind when its process is killed while it holds the lock (the table exists since the
        // first migration ran; the row is what is stale).
        DatabaseHarness.Sql(FileIn(dir), "INSERT INTO \"__EFMigrationsLock\" (\"Id\", \"Timestamp\") VALUES (1, '2026-01-01 00:00:00');");

        using var harness = new DatabaseHarness(dir.Path);
        var start = harness.StartAsync();

        // Without the clean-up the migrator waits for the row for ever: no result and no refusal line.
        Assert.Same(start, await Task.WhenAny(start, Task.Delay(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken)));
        Assert.True(await start, string.Join("\n", harness.Log.All));
        Assert.Equal(0L, DatabaseHarness.Sql(FileIn(dir), "SELECT COUNT(*) FROM \"__EFMigrationsLock\";"));
        // The operator can see that it happened.
        Assert.Contains(harness.Log.Lines(Microsoft.Extensions.Logging.LogLevel.Warning), l => l.Contains("__EFMigrationsLock") && l.Contains("entfernt"));
        Assert.Empty(harness.Critical);
    }

    [Fact]
    public async Task A_start_without_a_migration_lock_logs_nothing_about_one()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);

        using var harness = new DatabaseHarness(dir.Path);
        Assert.True(await harness.StartAsync());

        Assert.DoesNotContain(harness.Log.Lines(Microsoft.Extensions.Logging.LogLevel.Warning), l => l.Contains("__EFMigrationsLock"));
    }

    [Fact]
    public async Task The_copies_before_a_migration_are_trimmed_to_the_newest_ten_when_a_new_one_is_made()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        var folder = Path.Combine(dir.Path, "backups", "before-migration");
        Directory.CreateDirectory(folder);
        // Twelve copies of earlier starts (a migration that failed again and again), each with its checksum file.
        for (var day = 1; day <= 12; day++)
        {
            var name = Path.Combine(folder, $"klarix-before-20991231000000_Next-202601{day:00}-120000.db");
            await File.WriteAllTextAsync(name, "old copy", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(name + ".sha256", "x", TestContext.Current.CancellationToken);
        }

        using var harness = new DatabaseHarness(dir.Path);
        var startup = harness.Services.GetRequiredService<DatabaseStartup>();
        Assert.True(await startup.BackupBeforeMigrationAsync(["20991231000000_Next"], TestContext.Current.CancellationToken));

        var kept = Directory.GetFiles(folder, "*.db").Select(Path.GetFileName).Order().ToList();
        Assert.Equal(10, kept.Count);
        // The new copy is among them, the oldest ones are gone together with their checksum files.
        Assert.Contains(kept, n => !n!.Contains("202601", StringComparison.Ordinal));
        Assert.DoesNotContain("klarix-before-20991231000000_Next-20260101-120000.db", kept);
        Assert.DoesNotContain("klarix-before-20991231000000_Next-20260102-120000.db", kept);
        Assert.False(File.Exists(Path.Combine(folder, "klarix-before-20991231000000_Next-20260101-120000.db.sha256")));
        Assert.Contains("klarix-before-20991231000000_Next-20260112-120000.db", kept);
    }
}
