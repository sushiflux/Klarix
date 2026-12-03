using System.Globalization;
using Klarix.Api.Data.Models;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Security;
using Klarix.Api.Versioning;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Data.Postgres;

// The one-time move from PostgreSQL into klarix.db behind the seam DatabaseStartup uses. The move
// itself is ImportPipeline; this class adds the decisions around it: publishing the verified file (with the replaced file kept),
// the marker, the comparison at every start while DB_HOST is set, the re-import, and the two notes after the start (activity
// log, first start completed). Every method that can stop the start logs exactly one "Start abgebrochen: ..." line.
public sealed class PostgresImporter(
    DatabaseLocation location,
    IConfiguration configuration,
    IImportSourceFactory sources,
    IDbContextFactory<AppDbContext> contexts,
    ImportComparisonState status,
    TimeProvider time,
    ILoggerFactory loggerFactory,
    IServiceProvider services,
    ImportHooks? hooks = null) : IPostgresImporter
{
    public const string ActivityUserName = "Klarix";
    public const string ReplacedInfix = ".replaced-";

    private readonly ILogger _log = loggerFactory.CreateLogger(DatabaseStartup.LoggerCategory);

    private enum MoveKind { First, Reimport, Automatic }

    // ---------- the rows of the start ----------

    public Task<PostgresImportResult> ImportAsync(CancellationToken cancellationToken) =>
        MoveAsync(MoveKind.First, reimportToken: null, stamp: null, forCommand: false, cancellationToken);

    /// <summary>The command "import": like row R9, but without data it only says so (the command creates no database).</summary>
    public Task<PostgresImportResult> ImportForCommandAsync(CancellationToken cancellationToken) =>
        MoveAsync(MoveKind.First, reimportToken: null, stamp: null, forCommand: true, cancellationToken);

    public async Task<PostgresImportResult> FinishPublishAsync(CancellationToken cancellationToken)
    {
        try
        {
            _log.LogInformation("Eine bereits geprüfte Übernahme ({Ready}) wird als {File} veröffentlicht.",
                Path.GetFileName(location.ImportReadyPath), location.FilePath);
            await PublishAsync(Stamp(), record: null, cancellationToken);
            return PostgresImportResult.Done;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var errorId = ApiError.NewErrorId();
            _log.LogCritical(ex, DatabaseStartup.RefusalPrefix +
                "Die geprüfte Übernahme {Ready} konnte nicht als {File} veröffentlicht werden: {Cause}. Die Datei bleibt liegen; der nächste Start versucht es erneut. Fehler-ID {ErrorId}.",
                Path.GetFileName(location.ImportReadyPath), location.FilePath, ex.Message, errorId);
            return PostgresImportResult.Failed;
        }
    }

    public Task<PostgresImportResult> ReimportAsync(string token, CancellationToken cancellationToken)
    {
        var stamp = Stamp();
        _log.LogInformation("{Variable}={Token}: Die Daten werden neu aus PostgreSQL übernommen. Die bisherige Datei bleibt als {Name} erhalten.",
            DatabaseStartup.ReimportVariable, token, ReplacedName(stamp));
        return MoveAsync(MoveKind.Reimport, token, stamp, forCommand: false, cancellationToken);
    }

    public async Task<PostgresImportResult> CompareAsync(CancellationToken cancellationToken)
    {
        var record = await ReadRecordAsync(location.FilePath, cancellationToken);
        if (record is null)
        {
            _log.LogWarning("Der Übernahme-Eintrag in {File} ist unlesbar; der Vergleich mit PostgreSQL entfällt bei diesem Start.", location.FilePath);
            return PostgresImportResult.Done;
        }

        ImportSourceSettings settings;
        try
        {
            settings = ImportSourceSettings.FromConfiguration(configuration)!;
        }
        catch (ImportFailure failure)
        {
            _log.LogWarning("PostgreSQL {Source} ist nicht erreichbar; der Vergleich mit dem Stand der Übernahme entfällt bei diesem Start ({Cause}).",
                failure.SourceDisplay, failure.Cause);
            return PostgresImportResult.Done;
        }

        string? difference;
        await using (var source = sources.Create(settings, ImportPurpose.Compare))
        {
            try
            {
                difference = await DifferenceAsync(source, record, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var failure = ex as ImportFailure ?? source.Classify(ex);
                if (failure.IsConnectionProblem)
                {
                    _log.LogWarning("PostgreSQL {Source} ist nicht erreichbar; der Vergleich mit dem Stand der Übernahme entfällt bei diesem Start ({Cause}).",
                        settings.Display, failure.Cause);
                    return PostgresImportResult.Done;
                }
                difference = failure.Cause;
            }
        }

        if (difference is null)
        {
            status.PostgresUnchanged = true;
            _log.LogInformation("PostgreSQL {Source} ist seit der Übernahme am {Date} unverändert. Die DB_*-Angaben werden nicht mehr gebraucht.",
                settings.Display, record.ImportedAtText);
            return PostgresImportResult.Done;
        }

        status.PostgresUnchanged = false;
        if (record.FirstStartCompletedAt is null)
        {
            // Nobody ever worked with the moved file: taking the newer PostgreSQL state loses nothing.
            var stamp = Stamp();
            _log.LogInformation("PostgreSQL wurde nach der Übernahme geändert, die bisherige klarix.db wurde aber nie benutzt: Klarix übernimmt die Daten neu. Die bisherige Datei bleibt als {Name} erhalten.",
                ReplacedName(stamp));
            return await MoveAsync(MoveKind.Automatic, record.ReimportToken, stamp, forCommand: false, cancellationToken);
        }

        _log.LogCritical(DatabaseStartup.RefusalPrefix +
            "Die PostgreSQL-Datenbank {Source} wurde nach der Übernahme am {Date} noch geändert ({Difference}). Vermutlich lief zwischendurch eine ältere Klarix-Version. " +
            "Klarix entscheidet nicht selbst, welche Daten gelten. Daten aus SQLite behalten: DB_HOST und die übrigen DB_*-Angaben entfernen. " +
            "Daten aus PostgreSQL neu übernehmen: KLARIX_POSTGRES_REIMPORT auf das heutige Datum setzen (die jetzige klarix.db bleibt als klarix.db.replaced-<Zeit> erhalten).",
            settings.Display, record.ImportedAtText, difference);
        return PostgresImportResult.Failed;
    }

    public async Task AfterMigrationAsync(CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var row = await ImportRecord.RowAsync(db, cancellationToken);
        if (ImportRecord.Parse(row?.Value) is not { ActivityLogged: false } record) return;

        db.ActivityLogs.Add(new ActivityLog
        {
            UserId = null,
            Username = ActivityUserName,
            Action = LogActions.DatabaseImported,
            Category = LogCategories.Admin,
            OccurredAt = time.GetUtcNow().UtcDateTime,
            Detail = string.Create(CultureInfo.InvariantCulture,
                $"aus PostgreSQL {record.Source.Display} übernommen: {GermanCount.Tables(record.Tables.Count)}, {GermanCount.Rows(record.TotalRows)}, geprüft"),
        });
        row!.Value = (record with { ActivityLogged = true }).ToJson();
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkFirstStartCompletedAsync(CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var row = await ImportRecord.RowAsync(db, cancellationToken);
        if (ImportRecord.Parse(row?.Value) is not { FirstStartCompletedAt: null } record) return;
        row!.Value = (record with { FirstStartCompletedAt = time.GetUtcNow().UtcDateTime }).ToJson();
        await db.SaveChangesAsync(cancellationToken);
    }

    // ---------- the probe ----------

    /// <summary>"import --probe": the whole move into klarix-probe-&lt;time&gt;.db, never touching PostgreSQL or klarix.db.
    /// Exit code 0 done, 1 failed, 2 PostgreSQL has pending migrations.</summary>
    public async Task<int> ProbeAsync(CancellationToken cancellationToken)
    {
        ImportSourceSettings settings;
        try
        {
            settings = ImportSourceSettings.FromConfiguration(configuration)
                       ?? throw new ImportFailure("DB_HOST ist nicht gesetzt", "(DB_HOST fehlt)");
        }
        catch (ImportFailure failure)
        {
            LogProbeFailure(failure.SourceDisplay ?? "?", failure);
            return 1;
        }

        var probe = Path.Combine(location.DataRoot, $"klarix-probe-{Stamp()}.db");
        var pipeline = NewPipeline();
        await using var source = sources.Create(settings, ImportPurpose.Import);
        try
        {
            var outcome = await pipeline.RunAsync(source, ImportMode.Probe, probe + ".tmp", probe, null, cancellationToken);
            switch (outcome.Kind)
            {
                case ImportOutcomeKind.NoKlarixData:
                    _log.LogInformation("Die PostgreSQL-Datenbank {Source} enthält keine Klarix-Daten; der Probelauf hat nichts zu prüfen.", settings.Display);
                    return 0;
                case ImportOutcomeKind.ProbePending:
                    _log.LogWarning("Die PostgreSQL-Datenbank ist auf einem älteren Stand ({Count} Migration(en) offen). Der Probelauf ändert nichts an PostgreSQL und endet deshalb; die echte Übernahme bringt sie zuerst auf den letzten Stand.",
                        outcome.PendingMigrations);
                    return 2;
            }
            var record = outcome.Record!;
            _log.LogInformation("Probelauf abgeschlossen und geprüft: {Tables}, {Rows}, Dauer {Seconds} s, Gesamt-Prüfsumme {Checksum}. Probedatei {File}; PostgreSQL und klarix.db wurden nicht verändert.",
                GermanCount.Tables(record.Tables.Count), GermanCount.Rows(record.TotalRows), Seconds(record.DurationMs), ImportChecksum.Short(record.TotalSha256), probe);
            return 0;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogProbeFailure(settings.Display, ex as ImportFailure ?? source.Classify(ex));
            return 1;
        }
    }

    private void LogProbeFailure(string source, ImportFailure failure) =>
        _log.LogCritical(failure.InnerException ?? failure,
            "Probelauf abgebrochen: Die Übernahme aus PostgreSQL ({Source}) ist fehlgeschlagen: {Cause}. Es wurde nichts verändert. Fehler-ID {ErrorId}.",
            source, failure.Cause, ApiError.NewErrorId());

    // ---------- the move ----------

    private async Task<PostgresImportResult> MoveAsync(MoveKind kind, string? reimportToken, string? stamp, bool forCommand, CancellationToken cancellationToken)
    {
        ImportSourceSettings settings;
        try
        {
            settings = ImportSourceSettings.FromConfiguration(configuration)
                       ?? throw new ImportFailure("DB_HOST ist nicht gesetzt", "(DB_HOST fehlt)");
        }
        catch (ImportFailure failure)
        {
            LogMoveFailure(failure.SourceDisplay ?? "?", failure, 0);
            return PostgresImportResult.Failed;
        }

        var pipeline = NewPipeline();
        await using var source = sources.Create(settings, ImportPurpose.Import);
        try
        {
            var outcome = await pipeline.RunAsync(source, ImportMode.Real, location.ImportTempPath, location.ImportReadyPath, reimportToken, cancellationToken);
            if (outcome.Kind == ImportOutcomeKind.NoKlarixData)
            {
                if (kind != MoveKind.First)
                    throw new ImportFailure("die PostgreSQL-Datenbank enthält keine Klarix-Daten mehr (keine Tabelle __EFMigrationsHistory)");
                if (forCommand)
                    _log.LogInformation("Die PostgreSQL-Datenbank {Source} enthält keine Klarix-Daten; nichts übernommen.", settings.Display);
                else
                    _log.LogInformation("DB_HOST ist gesetzt, aber die PostgreSQL-Datenbank {Source} enthält keine Klarix-Daten. Klarix legt eine neue Datenbank in {File} an; die DB_*-Angaben werden nicht gebraucht.",
                        settings.Display, location.FilePath);
                return PostgresImportResult.NoKlarixData;
            }

            var record = outcome.Record!;
            await PublishAsync(stamp ?? Stamp(), record, cancellationToken);
            _log.LogInformation("Übernahme abgeschlossen und geprüft: {Tables}, {Rows}, Dauer {Seconds} s, Gesamt-Prüfsumme {Checksum}. Die Daten liegen jetzt in {File}. " +
                                "Die PostgreSQL-Datenbank bleibt unverändert; DB_HOST, DB_PORT, DB_NAME, DB_USER und DB_PASSWORD werden nicht mehr gebraucht und können entfernt werden, sobald alles stimmt.",
                GermanCount.Tables(record.Tables.Count), GermanCount.Rows(record.TotalRows), Seconds(record.DurationMs), ImportChecksum.Short(record.TotalSha256), location.FilePath);
            return PostgresImportResult.Done;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogMoveFailure(settings.Display, ex as ImportFailure ?? source.Classify(ex), pipeline.MigrationsRun);
            return PostgresImportResult.Failed;
        }
    }

    private void LogMoveFailure(string source, ImportFailure failure, int migrationsRun)
    {
        var addition = migrationsRun > 0
            ? string.Create(CultureInfo.InvariantCulture, $", bis auf {migrationsRun} ausgeführte Migration(en)")
            : "";
        _log.LogCritical(failure.InnerException ?? failure, DatabaseStartup.RefusalPrefix +
            "Die Übernahme aus PostgreSQL ({Source}) ist fehlgeschlagen: {Cause}. Es wurde keine klarix.db angelegt; die PostgreSQL-Datenbank ist unverändert{Addition}. Der nächste Start versucht es erneut. Fehler-ID {ErrorId}.",
            source, failure.Cause, addition, ApiError.NewErrorId());
    }

    /// <summary>
    /// Step 10: klarix.db.import.ready becomes klarix.db. An existing klarix.db (only on a re-import) is kept, together with its
    /// -wal and -shm, as klarix.db.replaced-&lt;time&gt;. The marker is written before the final rename: if the rename is lost,
    /// the next start still finds the .ready file first (row R2) and finishes it.
    /// </summary>
    private async Task PublishAsync(string stamp, ImportRecord? record, CancellationToken cancellationToken)
    {
        record ??= await ReadRecordAsync(location.ImportReadyPath, cancellationToken);
        await DatabaseMarker.Import(AppVersion(), record?.ImportedAt ?? time.GetUtcNow().UtcDateTime, record?.Source.Display ?? "unbekannt")
            .WriteAsync(location.MarkerPath, cancellationToken);

        if (File.Exists(location.FilePath))
        {
            // Fold the write-ahead log into the old file first, so the kept copy is complete on its own.
            try
            {
                await using var connection = await SqliteConnections.OpenMaintenanceAsync(location.FilePath, SqliteOpenMode.ReadWrite, cancellationToken);
                await SqliteConnections.ScalarTextAsync(connection, "PRAGMA wal_checkpoint(TRUNCATE);", cancellationToken);
            }
            catch (SqliteException ex)
            {
                _log.LogWarning("Das Schreibprotokoll der bisherigen {File} konnte vor dem Umbenennen nicht zurückgeschrieben werden ({Cause}); es wird mit umbenannt.",
                    location.FilePath, ex.Message);
            }
        }

        SqliteConnections.ClearPool(location.FilePath);
        SqliteConnections.ClearPool(location.ImportReadyPath);
        MoveGroup(location.FilePath, ReplacedPath(stamp));
        MoveGroup(location.ImportReadyPath, location.FilePath);
        SqliteConnections.ClearPool(location.FilePath);
    }

    // A database file moves only together with its -wal and -shm. The companions go first and the database last, so a -wal of
    // one file can never end up next to another database under the same name (SQLite would apply it to the wrong file).
    private static void MoveGroup(string from, string to)
    {
        foreach (var suffix in new[] { "-wal", "-shm", "" })
            if (File.Exists(from + suffix))
                File.Move(from + suffix, to + suffix);
    }

    // ---------- helpers ----------

    private async Task<string?> DifferenceAsync(IImportSource source, ImportRecord record, CancellationToken cancellationToken)
    {
        await source.OpenAsync(cancellationToken);
        var applied = await source.AppliedMigrationsAsync(cancellationToken);
        if (applied is null) return "keine Klarix-Daten mehr";
        var last = applied.Count > 0 ? applied[^1] : "";
        if (last != record.PostgresLastMigration) return $"Migrationsstand {record.PostgresLastMigration} → {last}";
        ImportPipeline.CheckSourceSchema(await source.ColumnsAsync(cancellationToken), log: null);
        return await ImportPipeline.FirstDifferenceAsync(source, record, cancellationToken);
    }

    private static async Task<ImportRecord?> ReadRecordAsync(string file, CancellationToken cancellationToken)
    {
        if (!File.Exists(file)) return null;
        // Read-write on purpose: a read-only connection to a WAL file leaves -wal and -shm behind when it closes.
        await using var connection = new SqliteConnection(SqliteConnections.Maintenance(file, SqliteOpenMode.ReadWrite));
        await connection.OpenAsync(cancellationToken);
        return (await ImportRecord.ReadAsync(connection, cancellationToken)).Record;
    }

    private ImportPipeline NewPipeline() => new(location, _log, time, AppVersion(), hooks);

    private string AppVersion() => services.GetService<VersionService>()?.EntryVersion ?? "v0.0.0";

    private string Stamp() => time.GetUtcNow().UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

    private string ReplacedPath(string stamp)
    {
        var path = location.FilePath + ReplacedInfix + stamp;
        // Two moves within the same second (tests, a crash loop) must not overwrite a kept file.
        for (var n = 2; File.Exists(path) || File.Exists(path + "-wal"); n++) path = location.FilePath + ReplacedInfix + stamp + "-" + n.ToString(CultureInfo.InvariantCulture);
        return path;
    }

    private string ReplacedName(string stamp) => Path.GetFileName(ReplacedPath(stamp));

    private static string Seconds(long milliseconds) => (milliseconds / 1000d).ToString("0.0", CultureInfo.InvariantCulture);
}
