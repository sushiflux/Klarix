using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Klarix.Api.Data.Postgres;

// The content checksum of the move. It is computed in .NET from the values as they were read, on
// each side with its own reader, so it compares what the app will see, not how each database happens to store it (12.50 in
// PostgreSQL and 12.5 in SQLite are the same amount). The encoding is pinned by tests; changing it breaks the comparison
// with the import records already stored in moved databases.
//
//   value:  null -> 0x00;  otherwise 0x01, length as Int32 little endian, then the bytes below
//   row:    SHA-256 over its values in the column order of ImportSchema
//   table:  SHA-256 over the row hashes in primary-key order
//   total:  SHA-256 over "<table>:<rows>:<hash>\n" for every table in ordinal order
public static class ImportChecksum
{
    /// <summary>The canonical bytes of one non-null value (without the null marker and the length).</summary>
    public static byte[] Canonical(ColumnKind kind, object value) => kind switch
    {
        ColumnKind.Int32 => Ascii(Convert.ToInt32(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)),
        ColumnKind.Int64 => Ascii(Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)),
        ColumnKind.Bool => Ascii((bool)value ? "1" : "0"),
        ColumnKind.Decimal => Ascii(DecimalText((decimal)value)),
        ColumnKind.String => Encoding.UTF8.GetBytes((string)value),
        ColumnKind.DateTime => Ascii(((DateTime)value).Ticks.ToString(CultureInfo.InvariantCulture)),
        ColumnKind.DateOnly => Ascii(((DateOnly)value).DayNumber.ToString(CultureInfo.InvariantCulture)),
        ColumnKind.Guid => Ascii(((Guid)value).ToString("D")),
        ColumnKind.Bytes => (byte[])value,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>Invariant decimal text without trailing zeros; every zero is "0" (12.50 -> 12.5, 0.00 -> 0, -0.0 -> 0).</summary>
    public static string DecimalText(decimal value)
    {
        if (value == 0m) return "0";
        var text = value.ToString(CultureInfo.InvariantCulture);
        if (text.Contains('.')) text = text.TrimEnd('0').TrimEnd('.');
        return text;
    }

    /// <summary>Appends one value (null marker, length, bytes) to a row buffer.</summary>
    public static void AppendValue(IBufferWriter<byte> row, ColumnKind kind, object? value)
    {
        if (value is null or DBNull)
        {
            row.Write([(byte)0x00]);
            return;
        }
        var bytes = Canonical(kind, value);
        Span<byte> head = stackalloc byte[5];
        head[0] = 0x01;
        BinaryPrimitives.WriteInt32LittleEndian(head[1..], bytes.Length);
        row.Write(head);
        row.Write(bytes);
    }

    public static byte[] RowHash(IReadOnlyList<ImportColumn> columns, IReadOnlyList<object?> values)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        for (var i = 0; i < columns.Count; i++) AppendValue(buffer, columns[i].Kind, values[i]);
        return SHA256.HashData(buffer.WrittenSpan);
    }

    /// <summary>SHA-256 over "&lt;table&gt;:&lt;rows&gt;:&lt;hash&gt;\n" in ordinal table order, lower-case hex.</summary>
    public static string Total(IEnumerable<TableChecksum> tables)
    {
        var text = new StringBuilder();
        foreach (var t in tables.OrderBy(t => t.Table, StringComparer.Ordinal))
            text.Append(t.Table).Append(':').Append(t.Rows.ToString(CultureInfo.InvariantCulture)).Append(':').Append(t.Sha256).Append('\n');
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    /// <summary>The first 12 hex characters, as the log lines show a checksum.</summary>
    public static string Short(string sha256) => sha256.Length > 12 ? sha256[..12] : sha256;

    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);
}

public sealed record TableChecksum(string Table, long Rows, string Sha256);

// Hashes the rows of one table in the order they are added (primary-key order).
public sealed class TableHasher(ImportTable table) : IDisposable
{
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly ArrayBufferWriter<byte> _row = new(256);

    public ImportTable Table { get; } = table;
    public long Rows { get; private set; }

    public void Add(IReadOnlyList<object?> values)
    {
        _row.ResetWrittenCount();
        for (var i = 0; i < Table.Columns.Count; i++) ImportChecksum.AppendValue(_row, Table.Columns[i].Kind, values[i]);
        _hash.AppendData(SHA256.HashData(_row.WrittenSpan));
        Rows++;
    }

    public TableChecksum Finish() => new(Table.Name, Rows, Convert.ToHexStringLower(_hash.GetHashAndReset()));

    public void Dispose() => _hash.Dispose();
}
