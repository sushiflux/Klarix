using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Klarix.Api.Data.Sqlite.Backups;

// A checksum of what the database CONTAINS, not of how the file looks. Two copies of the same data differ byte by byte (page
// order, free pages, the file change counter), so a checksum of the file cannot say "nothing changed since the last backup".
// This one reads every table of the copy, row by row in primary key order, and hashes the values with their SQLite storage class:
// table = hash over its rows, total = hash over "<table>:<rows>:<hash>" lines in alphabetical order.
// Run on a finished copy (no writer), never on the live file. It is deliberately not the checksum of the move from PostgreSQL (ImportChecksum): that one
// compares typed values of two different databases over the 19 tables of the first schema; this one compares two copies of the
// same SQLite file, whatever tables later migrations add, and must keep working after the PostgreSQL move is removed.
public static class ContentChecksum
{
    // The tables with the app's data; SQLite's own bookkeeping tables (sqlite_sequence and the like) are not content.
    public const string TablesSql = "SELECT name FROM sqlite_master WHERE type = 'table' AND substr(name, 1, 7) <> 'sqlite_' ORDER BY name;";

    public static async Task<string> ComputeAsync(string path, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(SqliteConnections.Maintenance(path, SqliteOpenMode.ReadOnly));
        await connection.OpenAsync(cancellationToken);

        var tables = await SqliteConnections.RowsAsync(connection,
            TablesSql, cancellationToken);
        tables.Sort(StringComparer.Ordinal);

        using var total = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var table in tables)
        {
            var (rows, hash) = await TableAsync(connection, table, cancellationToken);
            total.AppendData(Encoding.UTF8.GetBytes($"{table}:{rows}:{hash}\n"));
        }
        return Convert.ToHexStringLower(total.GetHashAndReset());
    }

    private static async Task<(long Rows, string Hash)> TableAsync(SqliteConnection connection, string table, CancellationToken cancellationToken)
    {
        var quoted = Quote(table);
        var order = await OrderByAsync(connection, quoted, cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT * FROM {quoted} ORDER BY {order};";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        // The column names belong to the content: a migration that adds a column changes what a backup holds.
        for (var i = 0; i < reader.FieldCount; i++) AppendText(hash, reader.GetName(i));

        var rows = 0L;
        var number = new byte[8];   // not a stackalloc span: this method is async
        while (await reader.ReadAsync(cancellationToken))
        {
            rows++;
            for (var i = 0; i < reader.FieldCount; i++)
            {
                switch (reader.GetValue(i))
                {
                    case DBNull:
                        hash.AppendData([0]);
                        break;
                    case long integer:
                        BinaryPrimitives.WriteInt64LittleEndian(number, integer);
                        hash.AppendData([1]);
                        hash.AppendData(number);
                        break;
                    case double real:
                        BinaryPrimitives.WriteInt64LittleEndian(number, BitConverter.DoubleToInt64Bits(real));
                        hash.AppendData([2]);
                        hash.AppendData(number);
                        break;
                    case string text:
                        AppendText(hash, text);
                        break;
                    case byte[] bytes:
                        hash.AppendData([4]);
                        AppendLength(hash, bytes.Length);
                        hash.AppendData(bytes);
                        break;
                    default:
                        // Microsoft.Data.Sqlite only returns the four storage classes above.
                        AppendText(hash, Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture) ?? "");
                        break;
                }
            }
            hash.AppendData([0xFF]);   // end of row
        }
        return (rows, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }

    // Rows are read in primary key order, so the same data gives the same checksum however the rows happen to lie in the file
    // (a row deleted and inserted again, a VACUUM). A table without a primary key falls back to its rowid.
    private static async Task<string> OrderByAsync(SqliteConnection connection, string quotedTable, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info({quotedTable});";
        var keys = new List<(int Position, string Column)>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken))
                if (reader.GetInt32(5) is > 0 and var position) keys.Add((position, reader.GetString(1)));
        return keys.Count == 0 ? "rowid" : string.Join(", ", keys.OrderBy(k => k.Position).Select(k => Quote(k.Column)));
    }

    private static string Quote(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static void AppendText(IncrementalHash hash, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        hash.AppendData([3]);
        AppendLength(hash, bytes.Length);
        hash.AppendData(bytes);
    }

    private static void AppendLength(IncrementalHash hash, int length)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, length);
        hash.AppendData(bytes);
    }
}
