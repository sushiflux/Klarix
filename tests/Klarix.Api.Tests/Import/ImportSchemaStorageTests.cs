using Klarix.Api.Data.Models;
using Klarix.Api.Data.Postgres;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Tests.Import;

// The move writes cells itself (prepared INSERTs), so a cell must be exactly what EF Core SQLite writes for the same CLR value:
// same storage class, same content. Otherwise the app would read the moved data differently (dates and amounts are compared
// as text in SQL). Measured here, not assumed: every kind with edge values goes through EF Core into one file and through the
// encoder of the move into another, then every cell is compared with typeof() and quote().
public class ImportSchemaStorageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // (table, row id, column, kind, CLR value as PostgreSQL hands it over)
    private readonly List<(string Table, int Id, string Column, ColumnKind Kind, object? Value)> _cells = [];

    [Fact]
    public async Task Every_kind_is_stored_exactly_as_EF_Core_stores_it()
    {
        using var dir = new TempDir();
        var efFile = Path.Combine(dir.Path, "ef.db");
        var importFile = Path.Combine(dir.Path, "import.db");

        await WriteThroughEfAsync(efFile);
        await WriteThroughImportAsync(efFile, importFile);

        foreach (var table in new[] { "Users", "Thresholds", "Accounts", "Transactions", "Debts", "WebAuthnCredentials", "SystemSettings" })
        {
            var expected = await RawCellsAsync(efFile, ImportSchema.Table(table));
            var actual = await RawCellsAsync(importFile, ImportSchema.Table(table));
            Assert.Equal(expected.Count, actual.Count);
            for (var i = 0; i < expected.Count; i++) Assert.Equal(expected[i], actual[i]);
        }
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task The_raw_cells_have_the_expected_storage_classes()
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, "ef.db");
        await WriteThroughEfAsync(file);

        await using var connection = new SqliteConnection(SqliteConnections.Maintenance(file, SqliteOpenMode.ReadOnly));
        await connection.OpenAsync(Ct);
        async Task<string> Cell(string sql) => Convert.ToString(await new SqliteCommand(sql, connection).ExecuteScalarAsync(Ct))!;

        Assert.Equal("text|2026-12-03 10:11:12.123456", await Cell("SELECT typeof(\"Date\") || '|' || \"Date\" FROM \"Transactions\" WHERE \"Id\" = 1"));
        Assert.Equal("text|2026-12-03 00:00:00", await Cell("SELECT typeof(\"Date\") || '|' || \"Date\" FROM \"Transactions\" WHERE \"Id\" = 2"));
        Assert.Equal("text|12.5", await Cell("SELECT typeof(\"Amount\") || '|' || \"Amount\" FROM \"Transactions\" WHERE \"Id\" = 1"));
        Assert.Equal("text|2026-02-28", await Cell("SELECT typeof(\"StartDate\") || '|' || \"StartDate\" FROM \"Debts\" WHERE \"Id\" = 2"));
        Assert.Equal("integer|1", await Cell("SELECT typeof(\"MustChangePassword\") || '|' || \"MustChangePassword\" FROM \"Users\" WHERE \"Id\" = 2"));
        Assert.Equal("blob", await Cell("SELECT typeof(\"PublicKey\") FROM \"WebAuthnCredentials\" WHERE \"Id\" = 2"));
        Assert.Equal("text", await Cell("SELECT typeof(\"AaGuid\") FROM \"WebAuthnCredentials\" WHERE \"Id\" = 2"));
        Assert.Equal("integer|4294967295", await Cell("SELECT typeof(\"SignCount\") || '|' || \"SignCount\" FROM \"WebAuthnCredentials\" WHERE \"Id\" = 3"));
        SqliteConnection.ClearAllPools();
    }

    private void Cell(string table, int id, string column, ColumnKind kind, object? value) => _cells.Add((table, id, column, kind, value));

    private async Task WriteThroughEfAsync(string file)
    {
        await ImportTargetFile.CreateAtInitialCreateAsync(file, Ct);
        var options = new DbContextOptionsBuilder<SqliteAppDbContext>().UseSqlite(SqliteConnections.Maintenance(file)).Options;
        await using var db = new SqliteAppDbContext(options);

        var created = new DateTime(2026, 12, 3, 8, 9, 10, DateTimeKind.Utc);
        db.Users.Add(new ApplicationUser { Id = 1, Username = "owner", NormalizedUsername = "OWNER", CreatedAt = created });

        // Strings, booleans, 64-bit integers, bytes: one user per value.
        var strings = new[] { "", "Äpfel, Öl und Straße", "Sparschwein 🐷🏦", "zwei\nZeilen\tund Tab", "Anführung ' \" ;" };
        var longs = new long?[] { long.MinValue, -1, 0, long.MaxValue, null };
        var handles = new byte[]?[] { [], [0, 1, 255], Enumerable.Range(0, 1000).Select(i => (byte)(i * 7)).ToArray(), null, [42] };
        for (var i = 0; i < strings.Length; i++)
        {
            var id = 2 + i;
            db.Users.Add(new ApplicationUser
            {
                Id = id, Username = "u" + id, NormalizedUsername = "U" + id, CreatedAt = created,
                DisplayName = strings[i], MustChangePassword = i % 2 == 0, TwoFactorLastTimeStep = longs[i], WebAuthnUserHandle = handles[i],
            });
            Cell("Users", id, "DisplayName", ColumnKind.String, strings[i]);
            Cell("Users", id, "MustChangePassword", ColumnKind.Bool, i % 2 == 0);
            Cell("Users", id, "TwoFactorLastTimeStep", ColumnKind.Int64, longs[i]);
            Cell("Users", id, "WebAuthnUserHandle", ColumnKind.Bytes, handles[i]);
        }

        // 32-bit integers.
        var ints = new[] { int.MinValue, -1, 0, int.MaxValue };
        for (var i = 0; i < ints.Length; i++)
        {
            db.Thresholds.Add(new Threshold { Id = i + 1, UserId = 1, Metric = "m" + i, Warn = ints[i], Crit = ints[^(i + 1)] });
            Cell("Thresholds", i + 1, "Warn", ColumnKind.Int32, ints[i]);
        }

        // Amounts without a precision keep every digit; PostgreSQL hands back the scale it stored.
        var balances = new[] { 123.456789012345678901234567m, 0m, -5m, 1.10m, 79228162514264337593543950335m, -0.0000000001m };
        for (var i = 0; i < balances.Length; i++)
        {
            db.Accounts.Add(new Account { Id = i + 1, UserId = 1, Name = "a" + i, CurrentBalance = balances[i] });
            Cell("Accounts", i + 1, "CurrentBalance", ColumnKind.Decimal, balances[i]);
        }

        // numeric(18,2) as PostgreSQL returns it (always two decimals) and timestamps with microseconds (PostgreSQL's precision).
        var amounts = new[] { 12.50m, 0.00m, -0.01m, 9999999999999999.99m, 100.00m, -1234.56m };
        var dates = new[]
        {
            new DateTime(2026, 12, 3, 10, 11, 12, DateTimeKind.Unspecified).AddTicks(1234560),
            new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Unspecified),
            new DateTime(1, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
            new DateTime(9999, 12, 31, 23, 59, 59, DateTimeKind.Unspecified).AddTicks(9999990),
            new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Unspecified).AddTicks(10),
            new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Unspecified).AddTicks(5000000),
        };
        for (var i = 0; i < amounts.Length; i++)
        {
            db.Transactions.Add(new Transaction { Id = i + 1, UserId = 1, Amount = amounts[i], Date = dates[i], Description = "t" + i });
            Cell("Transactions", i + 1, "Amount", ColumnKind.Decimal, amounts[i]);
            Cell("Transactions", i + 1, "Date", ColumnKind.DateTime, dates[i]);
        }

        // Dates and numeric(6,3).
        var days = new[] { new DateOnly(1, 1, 1), new DateOnly(2026, 2, 28), new DateOnly(9999, 12, 31) };
        var rates = new[] { 1.235m, 0.000m, 99.999m };
        var intro = new decimal?[] { null, 0.500m, 12.000m };
        for (var i = 0; i < days.Length; i++)
        {
            db.Debts.Add(new Debt { Id = i + 1, UserId = 1, Name = "d" + i, StartDate = days[i], InterestRate = rates[i], IntroInterestRate = intro[i], CreatedAt = created });
            Cell("Debts", i + 1, "StartDate", ColumnKind.DateOnly, days[i]);
            Cell("Debts", i + 1, "InterestRate", ColumnKind.Decimal, rates[i]);
            Cell("Debts", i + 1, "IntroInterestRate", ColumnKind.Decimal, intro[i]);
        }

        // GUIDs, blobs, uint (bigint in PostgreSQL).
        var guids = new[] { Guid.Empty, Guid.Parse("8a1c3e5f-0b2d-4c6e-9f7a-abcdefabcdef"), Guid.Parse("00000000-0000-0000-0000-00000000000a") };
        var keys = new byte[][] { [], [1, 2, 3], Enumerable.Range(0, 300).Select(i => (byte)i).ToArray() };
        var counts = new uint[] { 0, 1, uint.MaxValue };
        for (var i = 0; i < guids.Length; i++)
        {
            db.WebAuthnCredentials.Add(new WebAuthnCredential
            {
                Id = i + 1, UserId = 1, CredentialId = [(byte)i], PublicKey = keys[i], SignCount = counts[i], AaGuid = guids[i], Name = "k" + i, CreatedAt = created,
            });
            Cell("WebAuthnCredentials", i + 1, "AaGuid", ColumnKind.Guid, guids[i]);
            Cell("WebAuthnCredentials", i + 1, "PublicKey", ColumnKind.Bytes, keys[i]);
            Cell("WebAuthnCredentials", i + 1, "SignCount", ColumnKind.Int64, (long)counts[i]);
        }

        db.SystemSettings.Add(new SystemSetting { Key = "b", Value = "{\"x\": 1}" });
        db.SystemSettings.Add(new SystemSetting { Key = "Ä", Value = "" });
        await db.SaveChangesAsync(Ct);
    }

    // The import file: every row of the EF file read back through the decoder and written through the encoder, then each
    // recorded cell overwritten with the original CLR value through the same encoder.
    private async Task WriteThroughImportAsync(string efFile, string importFile)
    {
        await ImportTargetFile.CreateAtInitialCreateAsync(importFile, Ct);
        await using var source = await ImportTargetFile.OpenAsync(efFile, SqliteOpenMode.ReadOnly, Ct);
        await using var target = await ImportTargetFile.OpenForCopyAsync(importFile, Ct);
        foreach (var table in ImportSchema.CopyOrder)
        {
            await using var insert = ImportTargetFile.InsertCommand(target, table);
            await using var select = source.CreateCommand();
            select.CommandText = ImportTargetFile.SelectAll(table);
            await using var reader = await select.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                var row = table.Columns.Select((c, i) => ImportTargetFile.Decode(reader, i, c.Kind)).ToArray();
                ImportTargetFile.Bind(insert, table, row);
                await insert.ExecuteNonQueryAsync(Ct);
            }
        }

        foreach (var (table, id, column, kind, value) in _cells)
        {
            await using var update = target.CreateCommand();
            update.CommandText = $"UPDATE \"{table}\" SET \"{column}\" = $v WHERE \"Id\" = $id";
            var (type, encoded) = ImportTargetFile.Encode(kind, value);
            update.Parameters.Add(new SqliteParameter("$v", type) { Value = encoded });
            update.Parameters.AddWithValue("$id", id);
            Assert.Equal(1, await update.ExecuteNonQueryAsync(Ct));
        }
    }

    private static async Task<List<string>> RawCellsAsync(string file, ImportTable table)
    {
        await using var connection = await ImportTargetFile.OpenAsync(file, SqliteOpenMode.ReadOnly, Ct);
        await using var command = connection.CreateCommand();
        var cells = string.Join(" || '¦' || ", table.Columns.Select(c => $"'{c.Name}=' || typeof(\"{c.Name}\") || ':' || quote(\"{c.Name}\")"));
        command.CommandText = $"SELECT {cells} FROM \"{table.Name}\" ORDER BY \"{table.PrimaryKey}\"";
        var rows = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct)) rows.Add(reader.GetString(0));
        return rows;
    }
}
