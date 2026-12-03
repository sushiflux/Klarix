using Klarix.Api.Data;
using Klarix.Api.Data.Postgres;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Klarix.Api.Tests.Import;

// The frozen import schema is the bridge between two schemas that must never drift apart unnoticed: the SQLite file at
// InitialCreate (what the move writes into) and the PostgreSQL database after all PostgreSQL migrations (what it reads from).
// Stays in CI for as long as the move exists.
public class ImportSchemaMatchesInitialCreateTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void InitialCreate_is_the_first_migration_of_the_SQLite_context()
    {
        var options = new DbContextOptionsBuilder<SqliteAppDbContext>().UseSqlite("Data Source=:memory:").Options;
        using var db = new SqliteAppDbContext(options);
        Assert.Equal(ImportSchema.InitialCreateMigrationId, db.Database.GetMigrations().First());
    }

    [Fact]
    public async Task Tables_columns_types_nullability_and_keys_equal_a_file_migrated_to_InitialCreate()
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, "initial.db");
        await ImportTargetFile.CreateAtInitialCreateAsync(file, Ct);
        await using var connection = await ImportTargetFile.OpenAsync(file, SqliteOpenMode.ReadOnly, Ct);

        var tables = await ImportTargetFile.FirstColumnAsync(connection,
            "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '__EFMigrations%' ORDER BY name", Ct);
        Assert.Equal(ImportSchema.Tables.Select(t => t.Name).Order(StringComparer.Ordinal), tables.Order(StringComparer.Ordinal));
        Assert.Equal(19, tables.Count);

        foreach (var table in ImportSchema.Tables)
        {
            // name|declared type|notnull|pk, in file order
            var actual = await ImportTargetFile.FirstColumnAsync(connection,
                $"SELECT name || '|' || type || '|' || \"notnull\" || '|' || pk FROM pragma_table_info('{table.Name}') ORDER BY cid", Ct);
            var expected = table.Columns.Select(c =>
                $"{c.Name}|{SqliteType(c.Kind)}|{(c.Nullable ? 0 : 1)}|{(c.Name == table.PrimaryKey ? 1 : 0)}").ToList();
            Assert.Equal(expected, actual);

            var foreignKeys = await ImportTargetFile.FirstColumnAsync(connection,
                $"SELECT \"from\" || '>' || \"table\" FROM pragma_foreign_key_list('{table.Name}') ORDER BY \"from\"", Ct);
            Assert.Equal(table.ForeignKeys.Select(f => $"{f.Column}>{f.PrincipalTable}").Order(StringComparer.Ordinal), foreignKeys);
        }

        // AUTOINCREMENT on every integer key (InitialCreate's Sqlite:Autoincrement): sqlite_sequence exists and the CREATE
        // statements say so. Without it a re-used id could point an old reference at a new row.
        foreach (var table in ImportSchema.Tables.Where(t => t.HasIntegerKey))
        {
            var sql = await ImportTargetFile.FirstColumnAsync(connection, $"SELECT sql FROM sqlite_master WHERE type = 'table' AND name = '{table.Name}'", Ct);
            Assert.Contains("AUTOINCREMENT", sql.Single(), StringComparison.OrdinalIgnoreCase);
        }
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public void The_copy_order_puts_every_parent_before_its_children()
    {
        var order = ImportSchema.CopyOrder.Select(t => t.Name).ToList();
        Assert.Equal(ImportSchema.Tables.Count, order.Distinct().Count());
        foreach (var table in ImportSchema.Tables)
            foreach (var fk in table.ForeignKeys.Where(f => f.PrincipalTable != table.Name))
                Assert.True(order.IndexOf(fk.PrincipalTable) < order.IndexOf(table.Name), $"{fk.PrincipalTable} must come before {table.Name}");

        // Ties are alphabetical, so the order never depends on how the list happens to be written.
        Assert.Equal(["ActivityLogs", "SystemSettings", "Users"], order.Take(3));
        Assert.Equal(order, ImportSchema.Topological(ImportSchema.Tables.Reverse().ToList()).Select(t => t.Name));
    }

    [Fact]
    [Trait("Category", "PostgresImport")]
    public async Task Tables_columns_and_types_equal_PostgreSQL_after_all_PostgreSQL_migrations()
    {
        PgTest.Require();
        await using var database = await PgDatabase.CreateAsync();
        await using (var db = database.Context()) await db.Database.MigrateAsync(Ct);

        var source = new PostgresSource(database.Settings, 15);
        await using (source)
        {
            await source.OpenAsync(Ct);
            var columns = await source.ColumnsAsync(Ct);
            // Throws an ImportFailure naming the first difference (missing table or column, extra column, other type).
            ImportPipeline.CheckSourceSchema(columns, log: null);
            Assert.Equal(
                ImportSchema.Tables.Select(t => t.Name).Order(StringComparer.Ordinal),
                columns.Keys.Where(k => !k.StartsWith("__EFMigrations", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        }

        // Nullability on both sides: a column NOT NULL in the file but nullable in PostgreSQL could hold a value the copy cannot write.
        await using var connection = await database.OpenAsync();
        foreach (var table in ImportSchema.Tables)
        {
            await using var command = new NpgsqlCommand(
                "SELECT column_name, is_nullable FROM information_schema.columns WHERE table_schema = 'public' AND table_name = @t", connection);
            command.Parameters.AddWithValue("t", table.Name);
            await using var reader = await command.ExecuteReaderAsync(Ct);
            var nullable = new Dictionary<string, bool>();
            while (await reader.ReadAsync(Ct)) nullable[reader.GetString(0)] = reader.GetString(1) == "YES";
            foreach (var column in table.Columns)
                Assert.True(nullable[column.Name] == column.Nullable, $"{table.Name}.{column.Name}: nullable in PostgreSQL {nullable[column.Name]}, in the file {column.Nullable}");
        }
    }

    private static string SqliteType(ColumnKind kind) => kind switch
    {
        ColumnKind.Int32 or ColumnKind.Int64 or ColumnKind.Bool => "INTEGER",
        ColumnKind.Bytes => "BLOB",
        _ => "TEXT",
    };
}

// A throwaway PostgreSQL database on the test server (KLARIX_TEST_PG), dropped again at the end.
public sealed class PgDatabase : IAsyncDisposable
{
    private readonly NpgsqlConnectionStringBuilder _server;

    private PgDatabase(NpgsqlConnectionStringBuilder server, string name)
    {
        _server = server;
        Name = name;
    }

    public string Name { get; }

    public string ConnectionString => new NpgsqlConnectionStringBuilder(_server.ConnectionString) { Database = Name, Pooling = false }.ConnectionString;

    public ImportSourceSettings Settings => new(_server.Host ?? "127.0.0.1", _server.Port, Name, _server.Username ?? "postgres", _server.Password ?? "");

    /// <summary>DB_* settings pointing at this database, as the app reads them.</summary>
    public Dictionary<string, string?> DbSettings() => new()
    {
        ["DB_HOST"] = Settings.Host,
        ["DB_PORT"] = Settings.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["DB_NAME"] = Name,
        ["DB_USER"] = Settings.User,
        ["DB_PASSWORD"] = Settings.Password,
    };

    public static async Task<PgDatabase> CreateAsync(bool create = true)
    {
        PostgresSession.EnsureSwitch();
        var server = new NpgsqlConnectionStringBuilder(PgTest.ConnectionString);
        var database = new PgDatabase(server, "klarix_import_" + Guid.NewGuid().ToString("N")[..12]);
        if (create) await database.AdminAsync($"CREATE DATABASE \"{database.Name}\"");
        return database;
    }

    public PostgresAppDbContext Context() =>
        new(new DbContextOptionsBuilder<PostgresAppDbContext>().UseNpgsql(ConnectionString).Options);

    public async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    public async Task<bool> ExistsAsync()
    {
        var builder = new NpgsqlConnectionStringBuilder(_server.ConnectionString) { Database = "postgres", Pooling = false };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT COUNT(*) FROM pg_database WHERE datname = @n", connection);
        command.Parameters.AddWithValue("n", Name);
        return (long)(await command.ExecuteScalarAsync())! > 0;
    }

    public async Task<object?> ScalarAsync(string sql)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }

    public async Task ExecuteAsync(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private async Task AdminAsync(string sql)
    {
        var builder = new NpgsqlConnectionStringBuilder(_server.ConnectionString) { Database = "postgres", Pooling = false };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync() => await AdminAsync($"DROP DATABASE IF EXISTS \"{Name}\" WITH (FORCE)");
}
