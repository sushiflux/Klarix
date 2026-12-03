using Microsoft.Data.Sqlite;

namespace Klarix.Api.Data.Sqlite;

// Klarix's migrations create tables and indexes only, never a trigger or a view. A trigger in a database file runs inside the
// app on every matching write (e.g. make whoever signs in an administrator), a view can stand in for one of the app's tables.
// A file that reached the data folder another way than Klarix's own writing (a hand copy, a backup from a folder other people
// can write to) is untrusted, so both the start and the restore command refuse a file that holds one.
public static class ForeignSchemaObjects
{
    private const int MaxListed = 10;
    private const int MaxNameLength = 64;

    /// <summary>
    /// The triggers and views in the file, as printable German descriptions ("Trigger x", "Sicht y"), at most ten. The names come
    /// from the file, so they are shortened and stripped of control characters before anyone prints them. Empty when the file
    /// holds none.
    /// </summary>
    public static async Task<List<string>> FindAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        // Reading the schema must not run anything from it, whatever the connection was opened with.
        await SqliteConnections.ScalarTextAsync(connection, "PRAGMA trusted_schema=OFF;", cancellationToken);
        var rows = await SqliteConnections.RowsAsync(connection,
            "SELECT type, name FROM sqlite_master WHERE type IN ('trigger', 'view') ORDER BY type, name;", cancellationToken);
        return rows.Take(MaxListed).Select(row =>
        {
            var parts = row.Split('|', 2);
            var name = new string(parts[^1].Select(c => char.IsControl(c) ? '?' : c).Take(MaxNameLength).ToArray());
            return $"{(parts[0] == "trigger" ? "Trigger" : "Sicht")} {name}";
        }).ToList();
    }

    public static async Task<List<string>> FindAsync(string file, SqliteOpenMode mode, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(SqliteConnections.Maintenance(file, mode));
        await connection.OpenAsync(cancellationToken);
        return await FindAsync(connection, cancellationToken);
    }
}
