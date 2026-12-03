using Klarix.Api.Data.Sqlite;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Tests.Sqlite;
using Microsoft.Extensions.Logging;

namespace Klarix.Api.Tests.Backups;

// What is kept and what goes: newest N automatic backups, the daily copies of the last D days,
// the newest 10 before a migration; manual and before-restore backups are never touched.
public class BackupRetentionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // A stand-in backup (retention only looks at names, times and the .sha256 next to them).
    private static void Put(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, name), "not a real database");
        File.WriteAllText(Path.Combine(folder, name + ".sha256"), "00  " + name + "\n");
    }

    [Fact]
    public async Task Only_the_newest_automatic_backups_are_kept_and_their_checksum_files_go_with_the_rest()
    {
        using var kit = new BackupKit(new BackupOptions(6, KeepRecent: 3, 60, 10));
        for (var i = 0; i < 5; i++)
        {
            kit.Change("n", i.ToString());
            Assert.Equal(AutomaticBackupResult.Kept, await kit.Service.RunAutomaticAsync(Ct));
            kit.Time.Advance(TimeSpan.FromHours(6));
        }

        Assert.Equal(["klarix-20261205-220000.db", "klarix-20261206-040000.db", "klarix-20261206-100000.db"], kit.Files(BackupKind.Auto));
        Assert.Equal(6, Directory.GetFiles(kit.Folder(BackupKind.Auto)).Length);   // 3 backups + 3 .sha256, nothing else
        Assert.Equal(2, kit.Log.Lines(LogLevel.Information).Count(l => l.StartsWith("Alte Sicherungen entfernt: 1 ", StringComparison.Ordinal)));   // once per run that went over the limit
    }

    [Fact]
    public void Daily_copies_older_than_the_keep_days_go_and_the_boundary_day_stays()
    {
        using var kit = new BackupKit();   // now = 2026-12-05, 60 days: days before 2026-10-06 go
        var daily = kit.Folder(BackupKind.Daily);
        foreach (var name in new[] { "klarix-20261004.db", "klarix-20261005.db", "klarix-20261006.db", "klarix-20261204.db" }) Put(daily, name);

        var removed = kit.Service.ApplyRetention();

        Assert.Equal(2, removed);
        Assert.Equal(["klarix-20261006.db", "klarix-20261204.db"], kit.Files(BackupKind.Daily));
        Assert.False(File.Exists(Path.Combine(daily, "klarix-20261004.db.sha256")));
    }

    [Fact]
    public void The_newest_ten_backups_before_a_migration_are_kept()
    {
        using var kit = new BackupKit();
        var folder = kit.Folder(BackupKind.BeforeMigration);
        for (var day = 1; day <= 12; day++) Put(folder, $"klarix-before-20261203081549_InitialCreate-202611{day:00}-120000.db");

        kit.Service.ApplyRetention();

        var kept = kit.Files(BackupKind.BeforeMigration);
        Assert.Equal(10, kept.Length);
        Assert.DoesNotContain(kept, f => f.Contains("-20261101-", StringComparison.Ordinal) || f.Contains("-20261102-", StringComparison.Ordinal));
        Assert.Contains(kept, f => f.Contains("-20261112-", StringComparison.Ordinal));
    }

    [Fact]
    public void Manual_and_before_restore_backups_are_never_deleted_however_old_or_many()
    {
        using var kit = new BackupKit(new BackupOptions(6, KeepRecent: 1, KeepDailyDays: 1, 1));
        for (var i = 1; i <= 15; i++)
        {
            Put(kit.Folder(BackupKind.Manual), $"klarix-manual-2020010{i % 9 + 1}-1200{i:00}.db");
            Put(kit.Folder(BackupKind.BeforeRestore), $"klarix-before-restore-2020010{i % 9 + 1}-1200{i:00}.db");
        }

        kit.Service.ApplyRetention();

        Assert.Equal(15, kit.Files(BackupKind.Manual).Length);
        Assert.Equal(15, kit.Files(BackupKind.BeforeRestore).Length);
    }

    [Fact]
    public void A_cut_off_temporary_copy_is_cleaned_up_once_it_is_a_day_old_and_not_before()
    {
        using var kit = new BackupKit();
        var folder = kit.Folder(BackupKind.Auto);
        Directory.CreateDirectory(folder);
        var old = Path.Combine(folder, "klarix-20261201-100000.db.tmp");
        var fresh = Path.Combine(folder, "klarix-20261205-095900.db.tmp");
        File.WriteAllText(old, "x");
        File.WriteAllText(fresh, "x");
        File.SetLastWriteTimeUtc(old, BackupKit.Start.UtcDateTime.AddDays(-2));
        File.SetLastWriteTimeUtc(fresh, BackupKit.Start.UtcDateTime.AddMinutes(-1));

        kit.Service.ApplyRetention();

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(fresh));
    }

    [Fact]
    public async Task The_schedule_trims_the_migration_backups_at_the_start()
    {
        using var kit = new BackupKit();
        var folder = kit.Folder(BackupKind.BeforeMigration);
        for (var day = 1; day <= 12; day++) Put(folder, $"klarix-before-20261203081549_InitialCreate-202611{day:00}-120000.db");
        var scheduler = new BackupSchedulerService(kit.Service, kit.Time, kit.Logger<BackupSchedulerService>());

        await scheduler.StartAsync(Ct);
        try
        {
            await BackupKit.WaitForAsync(() => kit.Files(BackupKind.BeforeMigration).Length == 10, "the keep rule at the start");
        }
        finally
        {
            await scheduler.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task The_backup_before_a_migration_is_found_by_the_listing_with_its_kind()
    {
        using var dir = new Klarix.Api.Tests.Support.TempDir();
        DatabaseHarness.Prepare(dir.Path);
        using var harness = new DatabaseHarness(dir.Path);
        var location = harness.Location;
        Assert.True(await new DatabaseBackupService(location, BackupOptions.Defaults, TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<DatabaseBackupService>.Instance)
            .CreateAsync("x", Ct) is not null);
        Put(Path.Combine(location.BackupRoot, DatabaseStartup.BeforeMigrationFolder), "klarix-before-20261203081549_InitialCreate-20261203-081549.db");

        var list = harness.Services.GetService(typeof(IDatabaseBackup)) as IDatabaseBackup;
        var items = list!.List();

        Assert.Equal(2, items.Count);
        Assert.Contains(items, b => b.Kind == BackupKind.BeforeMigration && b.CreatedAt == new DateTime(2026, 12, 3, 8, 15, 49, DateTimeKind.Utc));
        Assert.Contains(items, b => b.Kind == BackupKind.Manual);
        Assert.Equal(items.OrderByDescending(b => b.CreatedAt).Select(b => b.Path), items.Select(b => b.Path));
    }
}
