namespace Klarix.Api.Data.Sqlite;

// What DatabaseStartup needs from the one-time move from PostgreSQL. The implementation lives in
// Data/Postgres and is registered by PostgresImportRegistration.AddPostgresImport. Every method that can end the start logs its
// own "Start abgebrochen: ..." line (with error id) and returns Failed; DatabaseStartup then only stops.
public interface IPostgresImporter
{
    /// <summary>Row R2: klarix.db.import.ready exists; finish publishing it as klarix.db (rename, marker, import record).</summary>
    Task<PostgresImportResult> FinishPublishAsync(CancellationToken cancellationToken);

    /// <summary>Row R4: KLARIX_POSTGRES_REIMPORT differs from the stored token; move the data again (the old file is kept).</summary>
    Task<PostgresImportResult> ReimportAsync(string token, CancellationToken cancellationToken);

    /// <summary>Row R5: klarix.db came from PostgreSQL and DB_HOST is still set; compare PostgreSQL with the state of the move.</summary>
    Task<PostgresImportResult> CompareAsync(CancellationToken cancellationToken);

    /// <summary>Row R9: no klarix.db yet and DB_HOST set; move the data. NoKlarixData: the PostgreSQL database holds no Klarix
    /// data, nothing was written, DatabaseStartup creates a new database (row R11).</summary>
    Task<PostgresImportResult> ImportAsync(CancellationToken cancellationToken);

    /// <summary>After the start migrations: write the activity-log row DatabaseImported once after a move.</summary>
    Task AfterMigrationAsync(CancellationToken cancellationToken);

    /// <summary>Right before the app takes requests: record that the moved file is in use (firstStartCompletedAt).</summary>
    Task MarkFirstStartCompletedAsync(CancellationToken cancellationToken);
}

public enum PostgresImportResult
{
    /// <summary>klarix.db is in place (or was already); go on.</summary>
    Done,
    /// <summary>The PostgreSQL database has no Klarix data; nothing was written, create a new database.</summary>
    NoKlarixData,
    /// <summary>The start must stop; the reason is already in the log.</summary>
    Failed,
}
