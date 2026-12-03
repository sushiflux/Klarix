using Klarix.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Tests.Sqlite;

// Every connection the app opens runs with the settings of the app (WAL in the file, the rest per connection).
public class SqlitePragmaTests
{
    [Fact]
    public async Task An_app_connection_has_WAL_full_sync_busy_timeout_foreign_keys_and_the_journal_limit()
    {
        using var dir = new TempDir();
        using var harness = new DatabaseHarness(dir.Path);
        Assert.True(await harness.StartAsync());

        await using var db = harness.Context();
        await db.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);
        var connection = db.Database.GetDbConnection();

        async Task<string?> Pragma(string name)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA {name};";
            return (await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))?.ToString();
        }

        Assert.Equal("wal", await Pragma("journal_mode"));
        Assert.Equal("2", await Pragma("synchronous"));            // 2 = FULL
        Assert.Equal("30000", await Pragma("busy_timeout"));
        Assert.Equal("1", await Pragma("foreign_keys"));
        Assert.Equal("67108864", await Pragma("journal_size_limit"));
        Assert.Equal("0", await Pragma("trusted_schema"));         // OFF: schema objects may call harmless functions only
    }

    [Fact]
    public async Task The_app_never_creates_a_missing_file_itself()
    {
        using var dir = new TempDir();
        using var harness = new DatabaseHarness(dir.Path);
        Assert.True(await harness.StartAsync());
        Klarix.Api.Data.Sqlite.SqliteConnections.ClearPool(harness.Location.FilePath);
        foreach (var f in Directory.GetFiles(dir.Path, "klarix.db*")) File.Delete(f);

        await using var db = harness.Context();
        await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() => db.SystemSettings.CountAsync(TestContext.Current.CancellationToken));
        Assert.False(File.Exists(harness.Location.FilePath));
    }
}
