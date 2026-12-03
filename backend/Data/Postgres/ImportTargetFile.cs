using System.Globalization;
using Klarix.Api.Data.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Klarix.Api.Data.Postgres;

// The SQLite side of the move: the new file at the schema of InitialCreate, how a value is written into it (exactly as EF Core
// writes the same CLR value, proven by ImportSchemaStorageTests) and read back for the verification.
public static class ImportTargetFile
{
    /// <summary>Creates the file (mode 600) and migrates it exactly to InitialCreate, never further.</summary>
    public static async Task CreateAtInitialCreateAsync(string path, CancellationToken cancellationToken)
    {
        SecureFiles.CreateEmpty(path);
        var options = new DbContextOptionsBuilder<SqliteAppDbContext>()
            .UseSqlite(SqliteConnections.Maintenance(path, SqliteOpenMode.ReadWriteCreate))
            .Options;
        await using var db = new SqliteAppDbContext(options);
        await db.GetService<IMigrator>().MigrateAsync(ImportSchema.InitialCreateMigrationId, cancellationToken);
    }

    /// <summary>A connection for writing the copy: no foreign-key checks while copying (they run once at the end), no fsync
    /// per commit (the file is thrown away on any failure and flushed once before it is published).</summary>
    public static async Task<SqliteConnection> OpenForCopyAsync(string path, CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(SqliteConnections.Maintenance(path, SqliteOpenMode.ReadWrite));
        await connection.OpenAsync(cancellationToken);
        await ExecuteAsync(connection, "PRAGMA foreign_keys=OFF; PRAGMA synchronous=NORMAL; PRAGMA journal_mode=DELETE;", cancellationToken);
        return connection;
    }

    public static async Task<SqliteConnection> OpenAsync(string path, SqliteOpenMode mode, CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(SqliteConnections.Maintenance(path, mode));
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    /// <summary>The prepared INSERT of all columns of a table, primary key included.</summary>
    public static SqliteCommand InsertCommand(SqliteConnection connection, ImportTable table)
    {
        var command = connection.CreateCommand();
        command.CommandText =
            $"INSERT INTO {Quote(table.Name)} ({string.Join(", ", table.Columns.Select(c => Quote(c.Name)))}) " +
            $"VALUES ({string.Join(", ", table.Columns.Select((_, i) => "$p" + i.ToString(CultureInfo.InvariantCulture)))});";
        for (var i = 0; i < table.Columns.Count; i++)
            command.Parameters.Add(new SqliteParameter("$p" + i.ToString(CultureInfo.InvariantCulture), null));
        return command;
    }

    /// <summary>Sets the parameters of an InsertCommand to one row (values in the column order of the table).</summary>
    public static void Bind(SqliteCommand insert, ImportTable table, IReadOnlyList<object?> values)
    {
        for (var i = 0; i < table.Columns.Count; i++)
        {
            var parameter = insert.Parameters[i];
            var (type, value) = Encode(table.Columns[i].Kind, values[i]);
            parameter.SqliteType = type;
            parameter.Value = value;
        }
    }

    /// <summary>
    /// The raw cell for a value: the storage class and content EF Core SQLite 11 writes for the same CLR value. Integers and
    /// booleans as INTEGER, bytes as BLOB; decimals, timestamps, dates and GUIDs as the text Microsoft.Data.Sqlite produces for
    /// a parameter of that type (decimal "0.0###…", DateTime "yyyy-MM-dd HH:mm:ss.FFFFFFF", DateOnly "yyyy-MM-dd", GUID upper case).
    /// </summary>
    public static (SqliteType Type, object Value) Encode(ColumnKind kind, object? value)
    {
        if (value is null or DBNull) return (SqliteType.Text, DBNull.Value);
        return kind switch
        {
            ColumnKind.Int32 => (SqliteType.Integer, (long)Convert.ToInt32(value, CultureInfo.InvariantCulture)),
            ColumnKind.Int64 => (SqliteType.Integer, Convert.ToInt64(value, CultureInfo.InvariantCulture)),
            ColumnKind.Bool => (SqliteType.Integer, (bool)value ? 1L : 0L),
            ColumnKind.Decimal => (SqliteType.Text, (decimal)value),
            ColumnKind.String => (SqliteType.Text, (string)value),
            ColumnKind.DateTime => (SqliteType.Text, (DateTime)value),
            ColumnKind.DateOnly => (SqliteType.Text, (DateOnly)value),
            ColumnKind.Guid => (SqliteType.Text, (Guid)value),
            ColumnKind.Bytes => (SqliteType.Blob, (byte[])value),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
    }

    /// <summary>Reads one cell back as the CLR value of its kind (the decoder of the verification).</summary>
    public static object? Decode(SqliteDataReader reader, int ordinal, ColumnKind kind)
    {
        if (reader.IsDBNull(ordinal)) return null;
        return kind switch
        {
            ColumnKind.Int32 => reader.GetFieldValue<int>(ordinal),
            ColumnKind.Int64 => reader.GetFieldValue<long>(ordinal),
            ColumnKind.Bool => reader.GetFieldValue<bool>(ordinal),
            ColumnKind.Decimal => reader.GetFieldValue<decimal>(ordinal),
            ColumnKind.String => reader.GetFieldValue<string>(ordinal),
            ColumnKind.DateTime => reader.GetFieldValue<DateTime>(ordinal),
            ColumnKind.DateOnly => reader.GetFieldValue<DateOnly>(ordinal),
            ColumnKind.Guid => reader.GetFieldValue<Guid>(ordinal),
            ColumnKind.Bytes => reader.GetFieldValue<byte[]>(ordinal),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
    }

    /// <summary>SELECT of all columns in schema order, rows in primary-key order (BINARY for text keys).</summary>
    public static string SelectAll(ImportTable table) =>
        $"SELECT {string.Join(", ", table.Columns.Select(c => Quote(c.Name)))} FROM {Quote(table.Name)} ORDER BY {Quote(table.PrimaryKey)};";

    /// <summary>Row count and content checksum of one table as it is stored in the file.</summary>
    public static async Task<TableChecksum> ChecksumAsync(SqliteConnection connection, ImportTable table, CancellationToken cancellationToken)
    {
        using var hasher = new TableHasher(table);
        await using var command = connection.CreateCommand();
        command.CommandText = SelectAll(table);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var values = new object?[table.Columns.Count];
        while (await reader.ReadAsync(cancellationToken))
        {
            for (var i = 0; i < values.Length; i++) values[i] = Decode(reader, i, table.Columns[i].Kind);
            hasher.Add(values);
        }
        return hasher.Finish();
    }

    /// <summary>The columns of every table of the file (PRAGMA table_info), without SQLite's and EF Core's own tables.</summary>
    public static async Task<Dictionary<string, List<string>>> ColumnsAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var tables = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '__EFMigrations%' ORDER BY name;";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) tables.Add(reader.GetString(0));
        }
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var table in tables)
        {
            var columns = new List<string>();
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT name FROM pragma_table_info({Literal(table)}) ORDER BY cid;";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) columns.Add(reader.GetString(0));
            result[table] = columns;
        }
        return result;
    }

    /// <summary>
    /// Keeps SQLite from handing out ids the PostgreSQL sequence already used (rows deleted later): the AUTOINCREMENT high-water
    /// mark becomes max(highest id in the table, last value of the PostgreSQL sequence).
    /// </summary>
    public static async Task SetSequenceAsync(SqliteConnection connection, string table, long value, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            "UPDATE sqlite_sequence SET seq = max(seq, $v) WHERE name = $t; " +
            "INSERT INTO sqlite_sequence (name, seq) SELECT $t, $v WHERE NOT EXISTS (SELECT 1 FROM sqlite_sequence WHERE name = $t);";
        command.Parameters.AddWithValue("$t", table);
        command.Parameters.AddWithValue("$v", value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task ExecuteAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task<List<string>> FirstColumnAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        var rows = new List<string>();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) rows.Add(reader.IsDBNull(0) ? "" : Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture) ?? "");
        return rows;
    }

    public static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";

    private static string Literal(string text) => "'" + text.Replace("'", "''") + "'";

    /// <summary>Deletes the file and its companions (journal, WAL); returns nothing, ignores what does not exist.</summary>
    public static void Delete(string path)
    {
        SqliteConnections.ClearPool(path);
        SecureFiles.DeleteExisting(path, path + "-journal", path + "-wal", path + "-shm");
    }
}
