using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Klarix.Api.Data.Sqlite;

// The connection strings and per-connection settings of the SQLite file, in one place.
public static class SqliteConnections
{
    // Waiting time for a lock held by another writer. Without it the measurement saw hundreds of "database is locked" under
    // load (a bank sync writing 2,000 rows at once next to readers); with 30 s none.
    public const int BusyTimeoutSeconds = 30;

    // 64 MiB: after a checkpoint SQLite truncates the write-ahead log back to at most this size.
    public const long JournalSizeLimitBytes = 64L * 1024 * 1024;

    // Run on every opened connection (see SqlitePragmaInterceptor). synchronous=FULL, because with NORMAL in WAL mode a power
    // loss can drop the last confirmed commit; for financial data (a booked transaction, a changed password, a consumed refresh
    // token) that is not acceptable, and one fsync per commit costs nothing at Klarix's write rate. foreign_keys comes from the
    // connection string. trusted_schema=OFF: whatever a trigger, view, generated column or default in the file would call is
    // restricted to harmless functions, so a planted schema object reaches no further than SQLite's own rules allow (the start
    // refuses such objects anyway, see ForeignSchemaObjects; this is the second line).
    public static readonly string PerConnectionPragmas =
        "PRAGMA trusted_schema=OFF; " +
        "PRAGMA synchronous=FULL; " +
        $"PRAGMA busy_timeout={BusyTimeoutSeconds * 1000}; " +
        $"PRAGMA journal_size_limit={JournalSizeLimitBytes};";

    // The app's own connections. Mode=ReadWrite on purpose: if the file disappears while Klarix runs, the next query fails
    // instead of SQLite silently creating a new, empty database. Only DatabaseStartup creates the file (see Create).
    public static string Runtime(string file) => new SqliteConnectionStringBuilder
    {
        DataSource = file,
        Mode = SqliteOpenMode.ReadWrite,
        Cache = SqliteCacheMode.Private,
        ForeignKeys = true,
        DefaultTimeout = BusyTimeoutSeconds,
        Pooling = true,
    }.ToString();

    // A short-lived connection outside the pool (start checks, checkpoint, backup source and copy). The given mode decides
    // whether a missing file is created.
    public static string Maintenance(string file, SqliteOpenMode mode = SqliteOpenMode.ReadWrite) => new SqliteConnectionStringBuilder
    {
        DataSource = file,
        Mode = mode,
        Cache = SqliteCacheMode.Private,
        ForeignKeys = true,
        DefaultTimeout = BusyTimeoutSeconds,
        Pooling = false,
    }.ToString();

    public static void ConfigureProvider(SqliteDbContextOptionsBuilder sqlite) =>
        sqlite.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);

    public static void ApplyPragmas(DbConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = PerConnectionPragmas;
        command.ExecuteNonQuery();
    }

    public static async Task ApplyPragmasAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = PerConnectionPragmas;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Opens a maintenance connection with the per-connection settings applied.
    public static async Task<SqliteConnection> OpenMaintenanceAsync(string file, SqliteOpenMode mode, CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(Maintenance(file, mode));
        try
        {
            await connection.OpenAsync(cancellationToken);
            await ApplyPragmasAsync(connection, cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    // Releases the pooled connections of the app's file (before the file is replaced or the app stops). Only this file's pool,
    // so another app in the same process (tests, an in-process host) keeps its own.
    public static void ClearPool(string file)
    {
        using var connection = new SqliteConnection(Runtime(file));
        SqliteConnection.ClearPool(connection);
    }

    public static async Task<string?> ScalarTextAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (await command.ExecuteScalarAsync(cancellationToken))?.ToString();
    }

    public static async Task<List<string>> RowsAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        var rows = new List<string>();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var cells = new string[reader.FieldCount];
            for (var i = 0; i < reader.FieldCount; i++) cells[i] = reader.IsDBNull(i) ? "" : reader.GetValue(i).ToString() ?? "";
            rows.Add(string.Join('|', cells));
        }
        return rows;
    }
}

// Applies the per-connection pragmas whenever EF Core opens a connection of the app (pooled connections included; the pragmas
// are cheap and idempotent). WAL itself is a property of the file and is set by DatabaseStartup.
public sealed class SqlitePragmaInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, Microsoft.EntityFrameworkCore.Diagnostics.ConnectionEndEventData eventData) =>
        SqliteConnections.ApplyPragmas(connection);

    public override Task ConnectionOpenedAsync(DbConnection connection, Microsoft.EntityFrameworkCore.Diagnostics.ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default) =>
        SqliteConnections.ApplyPragmasAsync(connection, cancellationToken);
}
