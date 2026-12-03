using Klarix.Api.Data.Sqlite;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Tests.Sqlite;
using Klarix.Api.Tests.Support;
using Microsoft.Data.Sqlite;

namespace Klarix.Api.Tests.Backups;

// A backup taken while the database is being written to must show a state that existed (never half of a transaction), and
// "restore" must give back exactly that state. The writer runs on a connection set up like the app's.
public class BackupConsistencyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Backups_under_write_load_are_consistent_and_restore_returns_exactly_the_backed_up_state()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        var location = new DatabaseLocation(dir.Path);
        var backups = new DatabaseBackupService(location, BackupOptions.Defaults, TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<DatabaseBackupService>.Instance);

        using var stop = new CancellationTokenSource();
        var written = 0;
        var writer = Task.Run(async () =>
        {
            await using var connection = await SqliteConnections.OpenMaintenanceAsync(location.FilePath, SqliteOpenMode.ReadWrite, Ct);
            var payload = new string('x', 2000);
            for (var i = 0; !stop.IsCancellationRequested; i++)
            {
                // Two rows that belong together: a backup must hold both or neither.
                await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(Ct);
                foreach (var side in new[] { "a", "b" })
                {
                    await using var insert = connection.CreateCommand();
                    insert.Transaction = transaction;
                    insert.CommandText = "INSERT INTO \"SystemSettings\" (\"Key\", \"Value\") VALUES ($k, $v);";
                    insert.Parameters.AddWithValue("$k", $"load.{side}.{i:000000}");
                    insert.Parameters.AddWithValue("$v", payload);
                    await insert.ExecuteNonQueryAsync(Ct);
                }
                await transaction.CommitAsync(Ct);
                Interlocked.Increment(ref written);
            }
        }, Ct);

        var made = new List<BackupInfo>();
        for (var i = 0; i < 6; i++)
        {
            await BackupKit.WaitForAsync(() => Volatile.Read(ref written) > (i + 1) * 20, "the writer to produce rows");
            made.Add(await backups.CreateAsync("load", Ct));
        }
        await stop.CancelAsync();
        await writer;
        Assert.True(written > 100);

        var counts = new List<long>();
        foreach (var backup in made)
        {
            var a = (long)BackupKit.Sql(backup.Path, "SELECT COUNT(*) FROM \"SystemSettings\" WHERE \"Key\" LIKE 'load.a.%';")!;
            var b = (long)BackupKit.Sql(backup.Path, "SELECT COUNT(*) FROM \"SystemSettings\" WHERE \"Key\" LIKE 'load.b.%';")!;
            Assert.Equal(a, b);
            Assert.Equal("ok", BackupKit.Sql(backup.Path, "PRAGMA integrity_check;"));
            counts.Add(a);
        }
        Assert.Equal(counts.Order().ToList(), counts);   // later backups never hold less than earlier ones
        Assert.True(counts[^1] > counts[0]);

        // Restore the middle backup over the live database, after the load.
        var chosen = made[3];
        var chosenChecksum = await ContentChecksum.ComputeAsync(chosen.Path, Ct);
        SqliteConnections.ClearPool(location.FilePath);
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = await RestoreCommand.RunAsync([chosen.FileName], location, output, error, TimeProvider.System, Ct);

        Assert.Equal(0, exit);
        Assert.Equal("", error.ToString());
        Assert.Equal(counts[3], (long)BackupKit.Sql(location.FilePath, "SELECT COUNT(*) FROM \"SystemSettings\" WHERE \"Key\" LIKE 'load.a.%';")!);
        Assert.Equal(chosenChecksum, await ContentChecksum.ComputeAsync(location.FilePath, Ct));
        Assert.Equal("ok", BackupKit.Sql(location.FilePath, "PRAGMA integrity_check;"));
        var rowsInBackup = (long)BackupKit.Sql(chosen.Path, "SELECT COUNT(*) FROM \"SystemSettings\";")!;
        Assert.Contains($"SystemSettings: {Klarix.Api.Data.GermanCount.Rows(rowsInBackup)}", output.ToString(), StringComparison.Ordinal);

        // What the restore replaced is still there, in full, as a backup of its own.
        var replaced = Assert.Single(Directory.GetFiles(Path.Combine(location.BackupRoot, "before-restore"), "*.db"));
        var replacedA = (long)BackupKit.Sql(replaced, "SELECT COUNT(*) FROM \"SystemSettings\" WHERE \"Key\" LIKE 'load.a.%';")!;
        var replacedB = (long)BackupKit.Sql(replaced, "SELECT COUNT(*) FROM \"SystemSettings\" WHERE \"Key\" LIKE 'load.b.%';")!;
        Assert.Equal(replacedA, replacedB);
        Assert.True(replacedA >= counts[^1]);   // everything the writer wrote up to the end of the load

        // And the app starts on it, with WAL set again.
        using var harness = new DatabaseHarness(dir.Path);
        Assert.True(await harness.StartAsync(), string.Join("\n", harness.Log.All));
        Assert.Equal("wal", BackupKit.Sql(location.FilePath, "PRAGMA journal_mode;"));
    }
}
