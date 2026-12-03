using System.Data;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Klarix.Api.Data.Postgres;

public sealed class PostgresSourceFactory : IImportSourceFactory
{
    public IImportSource Create(ImportSourceSettings settings, ImportPurpose purpose) =>
        new PostgresSource(settings, purpose == ImportPurpose.Compare ? 5 : 15);
}

// The PostgreSQL database of an installation that ran a PostgreSQL version of Klarix. Read only, except MigrateAsync (the
// pending PostgreSQL migrations, exactly what the start of a PostgreSQL version did). Never creates a database: the connection
// names the database directly, and a missing one is reported (3D000), never migrated (EF Core would create it).
public sealed class PostgresSource(ImportSourceSettings settings, int timeoutSeconds) : IImportSource
{
    private readonly string _connectionString = PostgresConnection.Build(settings, timeoutSeconds);
    private NpgsqlConnection? _connection;
    private IReadOnlyList<string>? _known;

    public ImportSourceSettings Settings { get; } = settings;

    public async Task OpenAsync(CancellationToken cancellationToken)
    {
        PostgresSession.EnsureSwitch();
        var connection = new NpgsqlConnection(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            _connection = connection;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await connection.DisposeAsync();
            throw ClassifyOpen(ex);
        }
    }

    private NpgsqlConnection Connection => _connection ?? throw new InvalidOperationException("OpenAsync first.");

    public async Task<long?> DatabaseSizeBytesAsync(CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT pg_database_size(current_database())", Connection);
        return await command.ExecuteScalarAsync(cancellationToken) is long size ? size : null;
    }

    public async Task<IReadOnlyList<string>?> AppliedMigrationsAsync(CancellationToken cancellationToken)
    {
        await using (var exists = new NpgsqlCommand("SELECT to_regclass('public.\"__EFMigrationsHistory\"') IS NOT NULL", Connection))
            if (await exists.ExecuteScalarAsync(cancellationToken) is not true) return null;

        var ids = new List<string>();
        await using var command = new NpgsqlCommand("SELECT \"MigrationId\" FROM public.\"__EFMigrationsHistory\"", Connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) ids.Add(reader.GetString(0));
        ids.Sort(StringComparer.Ordinal);
        return ids;
    }

    public IReadOnlyList<string> KnownMigrations
    {
        get
        {
            if (_known is not null) return _known;
            using var db = CreateContext();
            return _known = db.Database.GetMigrations().ToList();
        }
    }

    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        // The database exists (OpenAsync connected to it by name), so MigrateAsync cannot create one here.
        await using var db = CreateContext();
        StartupLogGate.Begin();
        try
        {
            await db.Database.MigrateAsync(cancellationToken);
        }
        finally
        {
            StartupLogGate.End();
        }
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<SourceColumn>>> ColumnsAsync(CancellationToken cancellationToken)
    {
        var tables = new Dictionary<string, List<SourceColumn>>(StringComparer.Ordinal);
        await using (var command = new NpgsqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE'", Connection))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken)) tables[reader.GetString(0)] = [];

        await using (var command = new NpgsqlCommand(
            "SELECT table_name, column_name, data_type FROM information_schema.columns WHERE table_schema = 'public' ORDER BY table_name, ordinal_position",
            Connection))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken))
                if (tables.TryGetValue(reader.GetString(0), out var columns))
                    columns.Add(new SourceColumn(reader.GetString(1), reader.GetString(2)));

        return tables.ToDictionary(t => t.Key, t => (IReadOnlyList<SourceColumn>)t.Value, StringComparer.Ordinal);
    }

    public async Task<IImportSnapshot> BeginSnapshotAsync(CancellationToken cancellationToken)
    {
        // One snapshot for the copy and the PostgreSQL checksums; READ ONLY, so not even a mistake could write.
        var transaction = await Connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        await using (var command = new NpgsqlCommand("SET TRANSACTION READ ONLY", Connection, transaction))
            await command.ExecuteNonQueryAsync(cancellationToken);
        return new Snapshot(Connection, transaction);
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null) await _connection.DisposeAsync();
        _connection = null;
    }

    private PostgresAppDbContext CreateContext()
    {
        PostgresSession.EnsureSwitch();
        var options = new DbContextOptionsBuilder<PostgresAppDbContext>()
            .UseNpgsql(_connectionString, o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
            .Options;
        return new PostgresAppDbContext(options);
    }

    /// <summary>The cause for a failed connect: sign-in refused, no such database, otherwise not reachable. The password
    /// never ends up in the text.</summary>
    public ImportFailure ClassifyOpen(Exception ex) => ex switch
    {
        PostgresException { SqlState: "28P01" or "28000" } =>
            new ImportFailure($"Anmeldung als {Settings.User} abgelehnt; DB_USER und DB_PASSWORD prüfen", inner: ex) { IsConnectionProblem = true },
        PostgresException { SqlState: "3D000" } =>
            new ImportFailure($"die Datenbank {Settings.Database} gibt es auf diesem Server nicht; DB_NAME prüfen", inner: ex) { IsConnectionProblem = true },
        _ => new ImportFailure($"PostgreSQL ist nicht erreichbar ({Settings.Scrub(Flatten(ex))})", inner: ex) { IsConnectionProblem = true },
    };

    /// <summary>The cause for an error after the connect: a broken connection is "not reachable"; anything else (an error
    /// PostgreSQL reported, a full disk on the SQLite side) is named with its own message.</summary>
    public ImportFailure Classify(Exception ex) => ex switch
    {
        PostgresException => new ImportFailure("PostgreSQL meldet: " + Settings.Scrub(Flatten(ex)), inner: ex),
        NpgsqlException => new ImportFailure($"PostgreSQL ist nicht erreichbar ({Settings.Scrub(Flatten(ex))})", inner: ex) { IsConnectionProblem = true },
        _ => new ImportFailure(Settings.Scrub(Flatten(ex)), inner: ex),
    };

    // "Failed to connect to 192.0.2.10:5432: Connection refused" reads better than the outer message alone.
    private static string Flatten(Exception ex)
    {
        var message = ex.Message.TrimEnd('.');
        if (ex.InnerException is { } inner && !string.IsNullOrWhiteSpace(inner.Message) && !message.Contains(inner.Message.TrimEnd('.'), StringComparison.Ordinal))
            message += ": " + inner.Message.TrimEnd('.');
        return message;
    }

    private sealed class Snapshot(NpgsqlConnection connection, NpgsqlTransaction transaction) : IImportSnapshot
    {
        public async IAsyncEnumerable<object?[]> ReadRowsAsync(ImportTable table, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var order = Quote(table.PrimaryKey) + (table.Key.Kind == ColumnKind.String ? " COLLATE \"C\"" : "");
            var sql = $"SELECT {string.Join(", ", table.Columns.Select(c => Quote(c.Name)))} FROM public.{Quote(table.Name)} ORDER BY {order}";
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var values = new object?[table.Columns.Count];
                for (var i = 0; i < values.Length; i++) values[i] = await ReadAsync(reader, i, table.Columns[i].Kind, cancellationToken);
                yield return values;
            }
        }

        public async Task<long?> SequenceValueAsync(ImportTable table, CancellationToken cancellationToken)
        {
            // pg_sequence_last_value is NULL while the sequence never handed out a value (is_called = false), and NULL for a
            // column without a sequence (pg_get_serial_sequence NULL).
            await using var command = new NpgsqlCommand(
                "SELECT pg_sequence_last_value(pg_get_serial_sequence(@table, @column)::regclass)", connection, transaction);
            command.Parameters.AddWithValue("table", "public." + Quote(table.Name));
            command.Parameters.AddWithValue("column", table.PrimaryKey);
            return await command.ExecuteScalarAsync(cancellationToken) is long value ? value : null;
        }

        public async ValueTask DisposeAsync()
        {
            // Nothing was written; ending the read-only transaction either way releases the snapshot.
            try { await transaction.RollbackAsync(); }
            catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { /* connection already gone */ }
            await transaction.DisposeAsync();
        }

        // Always the CLR type of the kind, never GetValue: date as DateOnly, jsonb as string, timestamp (legacy behaviour) as
        // DateTime with Kind Unspecified, bigint as long.
        private static async ValueTask<object?> ReadAsync(NpgsqlDataReader reader, int i, ColumnKind kind, CancellationToken ct)
        {
            if (await reader.IsDBNullAsync(i, ct)) return null;
            return kind switch
            {
                ColumnKind.Int32 => await reader.GetFieldValueAsync<int>(i, ct),
                ColumnKind.Int64 => await reader.GetFieldValueAsync<long>(i, ct),
                ColumnKind.Bool => await reader.GetFieldValueAsync<bool>(i, ct),
                ColumnKind.Decimal => await reader.GetFieldValueAsync<decimal>(i, ct),
                ColumnKind.String => await reader.GetFieldValueAsync<string>(i, ct),
                ColumnKind.DateTime => await reader.GetFieldValueAsync<DateTime>(i, ct),
                ColumnKind.DateOnly => await reader.GetFieldValueAsync<DateOnly>(i, ct),
                ColumnKind.Guid => await reader.GetFieldValueAsync<Guid>(i, ct),
                ColumnKind.Bytes => await reader.GetFieldValueAsync<byte[]>(i, ct),
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
            };
        }

        private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";
    }
}
