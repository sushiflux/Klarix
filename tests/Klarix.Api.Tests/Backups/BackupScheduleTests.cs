using Klarix.Api.Data.Sqlite;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Tests.Sqlite;
using Klarix.Api.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Klarix.Api.Tests.Backups;

// Schedule, "only when changed", daily copy and failure handling of the automatic backups.
public class BackupScheduleTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_first_backup_comes_two_minutes_after_the_start_and_then_every_interval()
    {
        using var kit = new BackupKit();
        var scheduler = new BackupSchedulerService(kit.Service, kit.Time, kit.Logger<BackupSchedulerService>());
        await scheduler.StartAsync(Ct);
        try
        {
            await kit.Time.WaitForTimerAsync(1);
            kit.Time.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(59));
            await Task.Delay(300, Ct);
            Assert.Empty(kit.Files(BackupKind.Auto));

            kit.Time.Advance(TimeSpan.FromSeconds(1));
            await BackupKit.WaitForAsync(() => kit.Files(BackupKind.Auto).Length == 1, "the first automatic backup");
            Assert.Equal("klarix-20261205-100200.db", kit.Files(BackupKind.Auto)[0]);

            await kit.Time.WaitForTimerAsync(2);
            kit.Change();
            kit.Time.Advance(TimeSpan.FromHours(5) + TimeSpan.FromMinutes(59));
            await Task.Delay(300, Ct);
            Assert.Single(kit.Files(BackupKind.Auto));

            kit.Time.Advance(TimeSpan.FromMinutes(1));
            await BackupKit.WaitForAsync(() => kit.Files(BackupKind.Auto).Length == 2, "the backup after the interval");
            Assert.Contains("klarix-20261205-160200.db", kit.Files(BackupKind.Auto));
        }
        finally
        {
            await scheduler.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task The_interval_follows_BACKUP_INTERVAL_HOURS()
    {
        using var kit = new BackupKit(BackupOptions.From(TestConfig.Of((BackupOptions.IntervalVariable, "1"))));
        var scheduler = new BackupSchedulerService(kit.Service, kit.Time, kit.Logger<BackupSchedulerService>());
        await scheduler.StartAsync(Ct);
        try
        {
            await kit.Time.WaitForTimerAsync(1);
            kit.Time.Advance(BackupOptions.FirstBackupDelay);
            await BackupKit.WaitForAsync(() => kit.Files(BackupKind.Auto).Length == 1, "the first backup");
            await kit.Time.WaitForTimerAsync(2);
            kit.Change();
            kit.Time.Advance(TimeSpan.FromHours(1));
            await BackupKit.WaitForAsync(() => kit.Files(BackupKind.Auto).Length == 2, "the backup an hour later");
        }
        finally
        {
            await scheduler.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task An_unchanged_database_is_not_backed_up_again_and_a_changed_one_is()
    {
        using var kit = new BackupKit();

        Assert.Equal(AutomaticBackupResult.Kept, await kit.Service.RunAutomaticAsync(Ct));
        kit.Time.Advance(TimeSpan.FromHours(6));
        Assert.Equal(AutomaticBackupResult.Unchanged, await kit.Service.RunAutomaticAsync(Ct));

        Assert.Single(kit.Files(BackupKind.Auto));
        Assert.All(Directory.GetFiles(kit.Folder(BackupKind.Auto), "*.sha256"), f => Assert.True(File.Exists(f[..^".sha256".Length]), "a checksum file without its backup"));
        Assert.Contains("Keine Änderung seit der letzten Sicherung - übersprungen.", kit.Log.Lines(LogLevel.Information));

        kit.Change();
        kit.Time.Advance(TimeSpan.FromHours(6));
        Assert.Equal(AutomaticBackupResult.Kept, await kit.Service.RunAutomaticAsync(Ct));
        Assert.Equal(2, kit.Files(BackupKind.Auto).Length);
        Assert.Null(kit.Service.LastError);
    }

    [Fact]
    public async Task A_file_that_only_looks_different_counts_as_unchanged()
    {
        using var kit = new BackupKit();
        kit.Change("a.one", "1");
        kit.Change("a.two", "2");
        Assert.Equal(AutomaticBackupResult.Kept, await kit.Service.RunAutomaticAsync(Ct));

        // A row deleted and written again, the file compacted, the log emptied: the bytes differ, the data does not.
        BackupKit.Sql(kit.DbFile, "DELETE FROM \"SystemSettings\" WHERE \"Key\" = 'a.one';");
        kit.Change("a.one", "1");
        BackupKit.Sql(kit.DbFile, "VACUUM;");
        BackupKit.Sql(kit.DbFile, "PRAGMA wal_checkpoint(TRUNCATE);");
        kit.Time.Advance(TimeSpan.FromHours(6));
        Assert.Equal(AutomaticBackupResult.Unchanged, await kit.Service.RunAutomaticAsync(Ct));

        kit.Change("a.one", "changed");
        kit.Time.Advance(TimeSpan.FromHours(6));
        Assert.Equal(AutomaticBackupResult.Kept, await kit.Service.RunAutomaticAsync(Ct));
    }

    [Fact]
    public async Task The_content_checksum_ignores_the_file_layout_and_sees_every_value()
    {
        using var kit = new BackupKit();
        kit.Change("k.one", "1");
        var first = await SqliteBackup.CreateVerifiedAsync(kit.DbFile, Path.Combine(kit.DataRoot, "x", "one.db"), Ct);
        BackupKit.Sql(kit.DbFile, "DELETE FROM \"SystemSettings\" WHERE \"Key\" = 'k.one';");
        BackupKit.Sql(kit.DbFile, "VACUUM;");
        kit.Change("k.one", "1");
        var second = await SqliteBackup.CreateVerifiedAsync(kit.DbFile, Path.Combine(kit.DataRoot, "x", "two.db"), Ct);
        kit.Change("k.one", "2");
        var third = await SqliteBackup.CreateVerifiedAsync(kit.DbFile, Path.Combine(kit.DataRoot, "x", "three.db"), Ct);

        var a = await ContentChecksum.ComputeAsync(first.Path, Ct);
        var b = await ContentChecksum.ComputeAsync(second.Path, Ct);
        var c = await ContentChecksum.ComputeAsync(third.Path, Ct);

        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.Matches("^[0-9a-f]{64}$", a);
    }

    [Fact]
    public async Task After_the_backup_folder_was_emptied_the_next_run_keeps_a_backup_although_nothing_changed()
    {
        using var kit = new BackupKit();
        await kit.Service.RunAutomaticAsync(Ct);
        foreach (var file in Directory.GetFiles(kit.Folder(BackupKind.Auto))) File.Delete(file);
        kit.Time.Advance(TimeSpan.FromHours(6));

        Assert.Equal(AutomaticBackupResult.Kept, await kit.Service.RunAutomaticAsync(Ct));
        Assert.Single(kit.Files(BackupKind.Auto));
    }

    [Fact]
    public async Task The_first_kept_backup_of_a_day_is_also_copied_as_the_daily_copy()
    {
        using var kit = new BackupKit();
        await kit.Service.RunAutomaticAsync(Ct);
        kit.Change();
        kit.Time.Advance(TimeSpan.FromHours(3));
        await kit.Service.RunAutomaticAsync(Ct);

        Assert.Equal(["klarix-20261205.db"], kit.Files(BackupKind.Daily));
        var daily = Path.Combine(kit.Folder(BackupKind.Daily), "klarix-20261205.db");
        await SqliteBackup.VerifyAsync(daily, Ct);
        Assert.Equal($"{await SqliteBackup.Sha256Async(daily, Ct)}  klarix-20261205.db\n", await File.ReadAllTextAsync(daily + ".sha256", Ct));
        Assert.Equal(BackupKit.Start.UtcDateTime, File.GetLastWriteTimeUtc(daily));

        kit.Change();
        kit.Time.Advance(TimeSpan.FromHours(24));
        await kit.Service.RunAutomaticAsync(Ct);

        Assert.Equal(["klarix-20261205.db", "klarix-20261206.db"], kit.Files(BackupKind.Daily));
        Assert.Equal(3, kit.Files(BackupKind.Auto).Length);
    }

    [Fact]
    public async Task A_failed_automatic_backup_is_a_warning_and_reported_never_fatal_and_the_next_one_clears_it()
    {
        using var kit = new BackupKit();
        // A file where the folder "auto" has to be: the backup cannot be written.
        Directory.CreateDirectory(kit.Location.BackupRoot);
        var blocker = Path.Combine(kit.Location.BackupRoot, "auto");
        await File.WriteAllTextAsync(blocker, "in the way", Ct);

        var result = await kit.Service.RunAutomaticAsync(Ct);

        Assert.Equal(AutomaticBackupResult.Failed, result);
        var failure = kit.Service.LastError;
        Assert.NotNull(failure);
        Assert.Equal("backup.failed", failure.Code);
        Assert.Matches("Fehler-ID [0-9A-F]{10}", failure.Message.In(Klarix.Api.Localization.UiLanguage.De));
        Assert.Matches("error ID [0-9A-F]{10}", failure.Message.In(Klarix.Api.Localization.UiLanguage.En));
        Assert.Equal(kit.Time.GetUtcNow().UtcDateTime, failure.At);
        var warning = Assert.Single(kit.Log.Lines(LogLevel.Warning));
        Assert.StartsWith("Sicherung fehlgeschlagen: ", warning);
        Assert.EndsWith("Die Datenbank ist unverändert.", warning);
        Assert.Equal("in the way", await File.ReadAllTextAsync(blocker, Ct));
        Assert.Equal("ok", BackupKit.Sql(kit.DbFile, "PRAGMA integrity_check;"));

        File.Delete(blocker);
        kit.Time.Advance(TimeSpan.FromHours(6));
        Assert.Equal(AutomaticBackupResult.Kept, await kit.Service.RunAutomaticAsync(Ct));
        Assert.Null(kit.Service.LastError);
    }

    [Fact]
    public async Task A_missing_database_file_is_a_failed_backup_not_a_crash()
    {
        using var kit = new BackupKit();
        File.Delete(kit.DbFile);

        Assert.Equal(AutomaticBackupResult.Failed, await kit.Service.RunAutomaticAsync(Ct));
        Assert.Equal("backup.failed", kit.Service.LastError?.Code);
        Assert.Empty(kit.Files(BackupKind.Auto));
    }

    [Fact]
    public async Task While_another_backup_runs_the_automatic_one_steps_aside_and_a_manual_one_says_busy()
    {
        using var kit = new BackupKit();
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var hooks = new SqliteBackupHooks { AfterCopy = async _ => { entered.SetResult(); await release.Task; } };
        var running = SqliteBackup.CreateVerifiedAsync(kit.DbFile, Path.Combine(kit.DataRoot, "other", "a.db"), hooks, Ct);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);

        var automatic = await kit.Service.RunAutomaticAsync(Ct);
        var manual = await Assert.ThrowsAsync<BackupException>(() => kit.Service.CreateAsync("manual", Ct));
        release.SetResult();
        await running;

        Assert.Equal(AutomaticBackupResult.Busy, automatic);
        Assert.Null(kit.Service.LastError);
        Assert.Equal("backup.busy", manual.Code);
        Assert.Empty(kit.Files(BackupKind.Auto));
    }

    [Fact]
    public void Schedule_and_keep_rules_come_from_the_settings_and_wrong_values_fall_back_with_a_warning()
    {
        var defaults = BackupOptions.From(TestConfig.Of());
        Assert.Equal((6, 20, 60, 10), (defaults.IntervalHours, defaults.KeepRecent, defaults.KeepDailyDays, defaults.KeepBeforeMigration));
        Assert.Empty(defaults.Problems);

        var set = BackupOptions.From(TestConfig.Of(("BACKUP_INTERVAL_HOURS", "12"), ("BACKUP_KEEP_RECENT", "5"), ("BACKUP_KEEP_DAILY_DAYS", "30")));
        Assert.Equal((12, 5, 30), (set.IntervalHours, set.KeepRecent, set.KeepDailyDays));

        var wrong = BackupOptions.From(TestConfig.Of(("BACKUP_INTERVAL_HOURS", "0"), ("BACKUP_KEEP_RECENT", "many"), ("BACKUP_KEEP_DAILY_DAYS", "-3")));
        Assert.Equal((6, 20, 60), (wrong.IntervalHours, wrong.KeepRecent, wrong.KeepDailyDays));
        Assert.Equal(3, wrong.Problems.Count);
        Assert.Contains("BACKUP_KEEP_RECENT=many ist ungültig", wrong.Problems[1]);
    }

    [Fact]
    public async Task The_program_can_back_up_in_process_through_the_registered_service()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        using var harness = new DatabaseHarness(dir.Path);
        Assert.True(await harness.StartAsync());

        var backup = harness.Services.GetRequiredService<IDatabaseBackup>();
        var created = await backup.CreateAsync("before-update", Ct);

        Assert.Same(harness.Services.GetRequiredService<DatabaseBackupService>(), backup);
        Assert.Equal(BackupKind.Manual, created.Kind);
        Assert.StartsWith("klarix-manual-before-update-", created.FileName);
        Assert.Equal(Path.Combine(dir.Path, "backups", "manual"), Path.GetDirectoryName(created.Path));
        await SqliteBackup.VerifyAsync(created.Path, Ct);
        Assert.Contains(backup.List(), b => b.Path == created.Path);
        Assert.Contains(harness.Services.GetServices<IHostedService>(), s => s is BackupSchedulerService);
    }

    [Fact]
    public async Task A_manual_backup_names_its_reason_safely_and_two_in_one_second_do_not_collide()
    {
        using var kit = new BackupKit();

        var plain = await kit.Service.CreateAsync("manual", Ct);
        var again = await kit.Service.CreateAsync("manual", Ct);
        var odd = await kit.Service.CreateAsync("../Vor dem Update!", Ct);
        var empty = await kit.Service.CreateAsync("  ", Ct);

        Assert.Equal("klarix-manual-20261205-100000.db", plain.FileName);
        Assert.Equal("klarix-manual-20261205-100000-2.db", again.FileName);
        Assert.Equal("klarix-manual-vor-dem-update-20261205-100000.db", odd.FileName);
        Assert.Equal("klarix-manual-20261205-100000-3.db", empty.FileName);
        Assert.All(new[] { plain, again, odd, empty }, b => Assert.Equal(kit.Folder(BackupKind.Manual), Path.GetDirectoryName(b.Path)));
        Assert.Equal(BackupKit.Start.UtcDateTime, plain.CreatedAt);
    }
}
