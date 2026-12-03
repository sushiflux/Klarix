using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Sqlite;

// The verified copy that every backup is built on; schedule, retention and restore have their
// own tests.
public class SqliteBackupTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Prepared(TempDir dir)
    {
        DatabaseHarness.Prepare(dir.Path);
        var file = Path.Combine(dir.Path, "klarix.db");
        DatabaseHarness.Sql(file, "INSERT INTO \"SystemSettings\" (\"Key\", \"Value\") VALUES ('test.kept', 'yes');");
        return file;
    }

    [Fact]
    public async Task A_backup_is_a_verified_self_contained_copy_with_its_checksum()
    {
        using var dir = new TempDir();
        var source = Prepared(dir);
        var target = Path.Combine(dir.Path, "backups", "manual", "klarix-manual-test.db");

        var backup = await SqliteBackup.CreateVerifiedAsync(source, target, Ct);

        Assert.Equal(target, backup.Path);
        Assert.Equal("yes", DatabaseHarness.Sql(target, "SELECT \"Value\" FROM \"SystemSettings\" WHERE \"Key\" = 'test.kept';"));
        Assert.Equal("delete", DatabaseHarness.Sql(target, "PRAGMA journal_mode;"));   // no -wal needed next to a backup
        Assert.Equal($"{backup.Sha256}  klarix-manual-test.db\n", await File.ReadAllTextAsync(target + ".sha256", Ct));
        Assert.Equal(backup.Sha256, await SqliteBackup.Sha256Async(target, Ct));
        Assert.False(File.Exists(target + ".tmp"));
        if (!OperatingSystem.IsWindows())
            Assert.Equal(Klarix.Api.Data.Sqlite.SecureFiles.OwnerOnly, File.GetUnixFileMode(target));
    }

    [Fact]
    public async Task A_damaged_copy_is_thrown_away_and_reported()
    {
        using var dir = new TempDir();
        var source = Prepared(dir);
        var target = Path.Combine(dir.Path, "backups", "klarix-broken.db");
        var hooks = new SqliteBackupHooks
        {
            AfterCopy = async temp =>
            {
                // Everything after the first page overwritten: the b-tree pages are garbage, the check must fail.
                await using var stream = new FileStream(temp, FileMode.Open, FileAccess.Write);
                var length = stream.Length;
                stream.Seek(4096, SeekOrigin.Begin);
                await stream.WriteAsync(Enumerable.Repeat((byte)0xAB, (int)(length - 4096)).ToArray(), Ct);
            },
        };

        var ex = await Assert.ThrowsAsync<BackupException>(() => SqliteBackup.CreateVerifiedAsync(source, target, hooks, Ct));

        Assert.Equal("backup.failed", ex.Code);
        Assert.Matches("Fehler-ID [0-9A-F]{10}", ex.Message);
        Assert.Empty(Directory.GetFiles(Path.Combine(dir.Path, "backups")));
        Assert.Equal("yes", DatabaseHarness.Sql(source, "SELECT \"Value\" FROM \"SystemSettings\" WHERE \"Key\" = 'test.kept';"));
    }

    [Fact]
    public async Task Only_one_backup_of_a_database_runs_at_a_time()
    {
        using var dir = new TempDir();
        var source = Prepared(dir);
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var hooks = new SqliteBackupHooks { AfterCopy = async _ => { entered.SetResult(); await release.Task; } };

        var first = SqliteBackup.CreateVerifiedAsync(source, Path.Combine(dir.Path, "backups", "a.db"), hooks, Ct);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        var ex = await Assert.ThrowsAsync<BackupException>(() => SqliteBackup.CreateVerifiedAsync(source, Path.Combine(dir.Path, "backups", "b.db"), Ct));
        release.SetResult();
        await first;

        Assert.Equal("backup.busy", ex.Code);
        Assert.True(File.Exists(Path.Combine(dir.Path, "backups", "a.db")));
    }

    [Fact]
    public async Task An_existing_target_is_never_overwritten()
    {
        using var dir = new TempDir();
        var source = Prepared(dir);
        var target = Path.Combine(dir.Path, "keep.db");
        await File.WriteAllTextAsync(target, "older backup", Ct);

        var ex = await Assert.ThrowsAsync<BackupException>(() => SqliteBackup.CreateVerifiedAsync(source, target, Ct));

        Assert.Equal("backup.failed", ex.Code);
        Assert.Equal("older backup", await File.ReadAllTextAsync(target, Ct));
    }
}
