using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using Klarix.Api.Data.Postgres;

namespace Klarix.Api.Tests.Import;

// The canonical encoding of the content checksum is pinned byte for byte: the import records of
// moved databases keep checksums computed with it, and every later start compares PostgreSQL against them.
public class ImportChecksumTests
{
    private static byte[] Encoded(ColumnKind kind, object? value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        ImportChecksum.AppendValue(buffer, kind, value);
        return buffer.WrittenSpan.ToArray();
    }

    private static byte[] Present(string ascii) => Present(Encoding.UTF8.GetBytes(ascii));

    private static byte[] Present(byte[] bytes) => [0x01, .. BitConverter.IsLittleEndian ? BitConverter.GetBytes(bytes.Length) : BitConverter.GetBytes(bytes.Length).Reverse(), .. bytes];

    [Fact]
    public void Null_is_a_single_zero_byte_and_differs_from_an_empty_string()
    {
        Assert.Equal([0x00], Encoded(ColumnKind.String, null));
        Assert.Equal([0x00], Encoded(ColumnKind.Int32, DBNull.Value));
        Assert.Equal([0x01, 0, 0, 0, 0], Encoded(ColumnKind.String, ""));
        Assert.Equal([0x01, 0, 0, 0, 0], Encoded(ColumnKind.Bytes, Array.Empty<byte>()));
    }

    [Theory]
    [InlineData(ColumnKind.Int32, 42, "42")]
    [InlineData(ColumnKind.Int32, -7, "-7")]
    [InlineData(ColumnKind.Int32, int.MinValue, "-2147483648")]
    [InlineData(ColumnKind.Int64, long.MinValue, "-9223372036854775808")]
    [InlineData(ColumnKind.Int64, 4294967295L, "4294967295")]
    [InlineData(ColumnKind.Bool, true, "1")]
    [InlineData(ColumnKind.Bool, false, "0")]
    public void Integers_and_booleans_are_invariant_digits(ColumnKind kind, object value, string text)
    {
        Assert.Equal(Present(text), Encoded(kind, value));
    }

    [Theory]
    [InlineData("12.50", "12.5")]
    [InlineData("12.5", "12.5")]
    [InlineData("0.00", "0")]
    [InlineData("0", "0")]
    [InlineData("-0.00", "0")]
    [InlineData("100", "100")]
    [InlineData("100.000", "100")]
    [InlineData("-0.01", "-0.01")]
    [InlineData("1.235", "1.235")]
    [InlineData("123.456789012345678901234567", "123.456789012345678901234567")]
    [InlineData("79228162514264337593543950335", "79228162514264337593543950335")]
    [InlineData("0.0000000001", "0.0000000001")]
    public void Decimals_drop_trailing_zeros_and_every_zero_is_0(string value, string text)
    {
        var parsed = decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(text, ImportChecksum.DecimalText(parsed));
        Assert.Equal(Present(text), Encoded(ColumnKind.Decimal, parsed));
    }

    [Fact]
    public void Timestamps_are_ticks_with_microseconds_and_ignore_the_kind()
    {
        var value = new DateTime(2026, 12, 3, 10, 11, 12, DateTimeKind.Unspecified).AddTicks(1234560);
        Assert.Equal(Present("639318894721234560"), Encoded(ColumnKind.DateTime, value));
        Assert.Equal(639318894721234560L, value.Ticks);
        Assert.Equal(Encoded(ColumnKind.DateTime, value), Encoded(ColumnKind.DateTime, DateTime.SpecifyKind(value, DateTimeKind.Utc)));
        Assert.NotEqual(Encoded(ColumnKind.DateTime, value), Encoded(ColumnKind.DateTime, value.AddTicks(10)));
    }

    [Fact]
    public void Dates_are_day_numbers_and_guids_lower_case_D()
    {
        Assert.Equal(Present("739952"), Encoded(ColumnKind.DateOnly, new DateOnly(2026, 12, 3)));
        Assert.Equal(739952, new DateOnly(2026, 12, 3).DayNumber);
        Assert.Equal(Present("8a1c3e5f-0b2d-4c6e-9f7a-abcdefabcdef"), Encoded(ColumnKind.Guid, Guid.Parse("8A1C3E5F-0B2D-4C6E-9F7A-ABCDEFABCDEF")));
    }

    [Fact]
    public void Strings_are_UTF8_and_bytes_are_themselves()
    {
        Assert.Equal(Present([0x41, 0xC3, 0xA4, 0xF0, 0x9F, 0x90, 0xB7]), Encoded(ColumnKind.String, "Aä🐷"));
        Assert.Equal(Present([0x00, 0xFF, 0x10]), Encoded(ColumnKind.Bytes, new byte[] { 0x00, 0xFF, 0x10 }));
    }

    [Fact]
    public void Row_table_and_total_hashes_follow_the_documented_composition()
    {
        var table = new ImportTable("T", "Id", [new ImportColumn("Id", ColumnKind.Int32, false), new ImportColumn("Name", ColumnKind.String, true)], []);
        var row1 = SHA256.HashData([.. Present("1"), .. Present("Äpfel")]);
        var row2 = SHA256.HashData([.. Present("2"), 0x00]);

        using var hasher = new TableHasher(table);
        hasher.Add([1, "Äpfel"]);
        hasher.Add([2, null]);
        var sum = hasher.Finish();

        Assert.Equal(2, sum.Rows);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData([.. row1, .. row2])), sum.Sha256);
        Assert.Equal(Convert.ToHexStringLower(row1), Convert.ToHexStringLower(ImportChecksum.RowHash(table.Columns, [1, "Äpfel"])));

        var empty = Convert.ToHexStringLower(SHA256.HashData([]));
        var total = ImportChecksum.Total([new TableChecksum("b", 0, empty), new TableChecksum("T", 2, sum.Sha256)]);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"T:2:{sum.Sha256}\nb:0:{empty}\n"))), total);
    }

    [Fact]
    public void Different_values_give_different_rows_and_the_short_form_has_12_characters()
    {
        var columns = new[] { new ImportColumn("A", ColumnKind.String, true), new ImportColumn("B", ColumnKind.String, true) };
        // The length prefix keeps ("ab", "") and ("a", "b") apart.
        Assert.NotEqual(ImportChecksum.RowHash(columns, ["ab", ""]), ImportChecksum.RowHash(columns, ["a", "b"]));
        Assert.NotEqual(ImportChecksum.RowHash(columns, ["", null]), ImportChecksum.RowHash(columns, [null, ""]));
        Assert.Equal("0123456789ab", ImportChecksum.Short("0123456789abcdef"));
    }
}
