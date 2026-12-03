using System.Globalization;

namespace Klarix.Api.Data.Postgres;

// Where the data of the move come from. The real source is PostgreSQL (PostgresSource); the abstraction exists so that the whole
// move (copy, verification, publishing, the decision rows of the start) is tested on every machine without a PostgreSQL server,
// and only the PostgreSQL specifics need one (CI job postgres-import).
public interface IImportSource : IAsyncDisposable
{
    ImportSourceSettings Settings { get; }

    /// <summary>Connects without ever creating the database. Throws ImportFailure with the cause of 2.5.</summary>
    Task OpenAsync(CancellationToken cancellationToken);

    /// <summary>Size of the database in bytes, null when it cannot be measured.</summary>
    Task<long?> DatabaseSizeBytesAsync(CancellationToken cancellationToken);

    /// <summary>The applied migrations in ordinal order; null when the database has no __EFMigrationsHistory (no Klarix data).</summary>
    Task<IReadOnlyList<string>?> AppliedMigrationsAsync(CancellationToken cancellationToken);

    /// <summary>Every migration of the frozen PostgreSQL history this build knows, in order.</summary>
    IReadOnlyList<string> KnownMigrations { get; }

    /// <summary>Applies the pending PostgreSQL migrations (what the start of a PostgreSQL version did).</summary>
    Task MigrateAsync(CancellationToken cancellationToken);

    /// <summary>Tables of the schema public with their columns (name and data type), in column order.</summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<SourceColumn>>> ColumnsAsync(CancellationToken cancellationToken);

    /// <summary>One consistent, read-only snapshot for the copy and the checksums.</summary>
    Task<IImportSnapshot> BeginSnapshotAsync(CancellationToken cancellationToken);

    /// <summary>The cause (in the fixed wording of the start-aborted line) for an error that came up after OpenAsync (a dropped connection and the like).</summary>
    ImportFailure Classify(Exception exception);
}

public interface IImportSnapshot : IAsyncDisposable
{
    /// <summary>The rows of a table in primary-key order (text keys in byte order), values in the column order of the table.</summary>
    IAsyncEnumerable<object?[]> ReadRowsAsync(ImportTable table, CancellationToken cancellationToken);

    /// <summary>The last value handed out by the id sequence of the table; null when it never handed one out.</summary>
    Task<long?> SequenceValueAsync(ImportTable table, CancellationToken cancellationToken);
}

public sealed record SourceColumn(string Name, string DataType);

public enum ImportPurpose
{
    /// <summary>The move itself (and the probe): connection timeout 15 s.</summary>
    Import,
    /// <summary>The comparison at every start while DB_HOST is set: connection timeout 5 s.</summary>
    Compare,
}

public interface IImportSourceFactory
{
    IImportSource Create(ImportSourceSettings settings, ImportPurpose purpose);
}

// The DB_* settings of the move. DB_NAME and DB_PORT count as not set when empty (Unraid passes empty template fields as empty
// variables). The password is kept here only to connect; it never appears in a log line, an error text or a file.
public sealed record ImportSourceSettings(string Host, int Port, string Database, string User, string Password)
{
    public const int DefaultPort = 5432;

    /// <summary>"host:port/database", as every log line names the source.</summary>
    public string Display => $"{Host}:{Port.ToString(CultureInfo.InvariantCulture)}/{Database}";

    /// <summary>The settings, or null when DB_HOST is not set. Throws ImportFailure for an invalid DB_PORT.</summary>
    public static ImportSourceSettings? FromConfiguration(IConfiguration configuration)
    {
        var host = configuration["DB_HOST"]?.Trim();
        if (string.IsNullOrEmpty(host)) return null;
        var database = configuration["DB_NAME"]?.Trim() is { Length: > 0 } name ? name : PostgresConnection.LegacyDefaultDatabaseName;
        var portText = configuration["DB_PORT"]?.Trim();
        var port = DefaultPort;
        if (!string.IsNullOrEmpty(portText) &&
            (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535))
            throw new ImportFailure($"DB_PORT ist keine gültige Portnummer (1-65535): \"{portText}\"",
                $"{host}:{portText}/{database}");
        return new ImportSourceSettings(host, port, database, configuration["DB_USER"]?.Trim() ?? "", configuration["DB_PASSWORD"] ?? "");
    }

    // Never print the password, also not through a record's generated ToString.
    public override string ToString() => Display;

    /// <summary>Removes the password from a text that came from elsewhere (a driver message), should it ever contain it.</summary>
    public string Scrub(string text) =>
        Password.Length >= 3 ? text.Replace(Password, "***", StringComparison.Ordinal) : text;
}

// A failed move with its cause in the fixed wording of the start-aborted line. SourceDisplay is "host:port/db" when the settings could not be
// read completely (invalid DB_PORT); otherwise the importer names the source itself.
public sealed class ImportFailure(string cause, string? source = null, Exception? inner = null) : Exception(cause, inner)
{
    public string Cause { get; } = cause;
    public string? SourceDisplay { get; } = source;

    /// <summary>True for the causes that mean "the server could not be used" (not reachable, sign-in refused, no such
    /// database): the comparison at start only warns about those.</summary>
    public bool IsConnectionProblem { get; init; }
}
