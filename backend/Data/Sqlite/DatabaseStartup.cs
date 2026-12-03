using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Security;
using Klarix.Api.Versioning;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Data.Sqlite;

// Everything that happens to the database before the app takes its first request: which file to use, whether to create a
// new one, move the data from PostgreSQL or refuse to start, then the backup before pending migrations, the migrations, WAL
// and a checkpoint. The rows R0-R11 (and N1, the schema check) are the decisions of the start, each marked below, and are checked in exactly
// this order. Every refusal is one critical log line starting with "Start abgebrochen: "; the caller then ends the process
// with exit code 1. Nothing here ever deletes or empties a database.
public sealed class DatabaseStartup(
    DatabaseLocation location,
    IConfiguration configuration,
    SingleInstanceLock instanceLock,
    StorageLocationCheck storageCheck,
    WalCheckpointService checkpoint,
    IPostgresImporter importer,
    IDbContextFactory<SqliteAppDbContext> contexts,
    TimeProvider time,
    ILoggerFactory loggerFactory,
    IServiceProvider services)
{
    public const string LoggerCategory = "Klarix.Api.Startup";
    public const string RefusalPrefix = DbProviders.RefusalPrefix;

    // Settings read here (the names are the operator-facing settings).
    public const string NewDatabaseVariable = "KLARIX_NEW_DATABASE";
    public const string ReimportVariable = "KLARIX_POSTGRES_REIMPORT";
    public const string SecretsCreatedVariable = "KLARIX_SECRETS_CREATED";
    public const string ImportRecordKey = "database.import";
    public const string BeforeMigrationFolder = "before-migration";
    // The table EF Core's SQLite migrator uses as its lock.
    public const string MigrationLockTable = "__EFMigrationsLock";

    private static readonly string[] SecretsFiles = ["klarix_secrets.env", "fluxo_secrets.env"];

    private readonly ILogger _log = loggerFactory.CreateLogger(LoggerCategory);

    /// <summary>Runs the start sequence. False: the start must stop (the reason is in the log).</summary>
    public static Task<bool> RunAsync(IServiceProvider services, CancellationToken cancellationToken = default) =>
        services.GetRequiredService<DatabaseStartup>().RunAsync(cancellationToken);

    /// <summary>Called right before the app takes requests (after the seeders and the setup code).</summary>
    public static Task MarkFirstStartCompletedAsync(IServiceProvider services, CancellationToken cancellationToken = default) =>
        services.GetRequiredService<IPostgresImporter>().MarkFirstStartCompletedAsync(cancellationToken);

    public async Task<bool> RunAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await RunCoreAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var errorId = ApiError.NewErrorId();
            _log.LogCritical(ex,
                RefusalPrefix + "Die Datenbank {File} konnte nicht geöffnet oder eingerichtet werden: {Cause}. Fehler-ID {ErrorId}.",
                location.FilePath, ex.Message, errorId);
            return false;
        }
    }

    private async Task<bool> RunCoreAsync(CancellationToken cancellationToken)
    {
        LogObsoleteSettings();
        Directory.CreateDirectory(location.DataRoot);

        // R0: one Klarix process per data folder.
        if (!instanceLock.TryAcquire())
            return Refuse("Ein anderer Klarix-Prozess nutzt den Datenordner {DataRoot} bereits (Sperrdatei klarix.lock). " +
                          "Je Datenordner darf nur eine Klarix-Instanz laufen.", location.DataRoot);

        if (storageCheck.Run(location.DataRoot) is { } fileSystem)
            _log.LogWarning("Der Datenordner {DataRoot} liegt auf einem Netz- oder FUSE-Dateisystem ({FileSystem}). SQLite braucht einen lokalen Datenträger; unter Unraid einen Pfad wie /mnt/cache/appdata/klarix verwenden.",
                location.DataRoot, fileSystem);

        // X is looked at before anything in this process could write keys into the data folder.
        var trace = PreviousInstallationTrace();

        // R1: leftovers of an interrupted move are never used.
        var leftovers = SecureFiles.DeleteExisting(location.ImportTempPath, location.ImportTempPath + "-journal");
        if (leftovers.Count > 0)
            _log.LogInformation("Reste einer abgebrochenen Übernahme entfernt: {Files}.", string.Join(", ", leftovers));

        // R2: a verified copy that was not renamed into place yet.
        if (File.Exists(location.ImportReadyPath) &&
            await importer.FinishPublishAsync(cancellationToken) == PostgresImportResult.Failed)
            return false;

        var fileExists = File.Exists(location.FilePath);
        var markerExists = File.Exists(location.MarkerPath);
        var postgresConfigured = !string.IsNullOrWhiteSpace(configuration["DB_HOST"]);
        var createdNow = false;

        if (fileExists)
        {
            // R3: never run on a database of a newer version.
            if (await UnknownMigrationAsync(cancellationToken) is { } unknown)
                return Refuse("Die Datenbank {File} stammt von einer neueren Klarix-Version (Migration {Migration} ist hier unbekannt). " +
                              "Klarix wechselt nie auf eine ältere Version: die neuere Version wieder starten oder eine Sicherung dieser Version zurückspielen.",
                              location.FilePath, unknown);

            // N1: a file that got into place another way than the restore command (a hand copy) is untrusted. Klarix's
            // migrations never create a trigger or a view; one in the file would run with the app's rights.
            if (await ForeignSchemaObjects.FindAsync(location.FilePath, SqliteOpenMode.ReadWrite, cancellationToken) is { Count: > 0 } foreign)
                return Refuse("Die Datenbank {File} enthält Datenbank-Objekte, die Klarix nie anlegt ({Objects}). " +
                              "Sie stammt nicht unverändert aus Klarix und wird nicht gestartet. Klarix beenden und eine saubere Sicherung mit dem Befehl restore einspielen (Handbuch, Datensicherung). " +
                              "Die Datenbank wurde nicht verändert.",
                              location.FilePath, string.Join(", ", foreign));

            var record = postgresConfigured ? await ImportRecordAsync(cancellationToken) : null;
            var reimport = configuration[ReimportVariable]?.Trim();
            if (postgresConfigured && record is not null && !string.IsNullOrEmpty(reimport) && reimport != record.Value.Token)
            {
                // R4
                if (await importer.ReimportAsync(reimport, cancellationToken) == PostgresImportResult.Failed) return false;
            }
            else if (postgresConfigured && record is not null)
            {
                // R5
                if (await importer.CompareAsync(cancellationToken) == PostgresImportResult.Failed) return false;
            }
            else if (postgresConfigured)
            {
                // R6
                _log.LogWarning("DB_HOST ist gesetzt, wird aber ignoriert: die Daten liegen bereits in {File} (nicht aus PostgreSQL übernommen).",
                    location.FilePath);
            }

            // R7
            if (!markerExists) await DatabaseMarker.New(AppVersion(), time.GetUtcNow().UtcDateTime).WriteAsync(location.MarkerPath, cancellationToken);
        }
        else if (markerExists)
        {
            // R8: the database of this folder is gone; never start over silently.
            var marker = DatabaseMarker.Read(location.MarkerPath);
            return Refuse("Die Datenbankdatei {File} fehlt, obwohl in diesem Datenordner schon eine Klarix-Datenbank war ({Kind}, angelegt am {CreatedAt}). " +
                          "Eine Sicherung zurückspielen (Handbuch, Datensicherung) oder, für einen bewussten Neuanfang, die Datei klarix-database.json löschen.",
                          location.FilePath, marker?.Kind ?? "unbekannt",
                          marker is null ? "unbekannt" : marker.CreatedAt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", System.Globalization.CultureInfo.InvariantCulture));
        }
        else if (postgresConfigured)
        {
            // R9
            switch (await importer.ImportAsync(cancellationToken))
            {
                case PostgresImportResult.Failed:
                    return false;
                case PostgresImportResult.NoKlarixData:
                    await CreateNewDatabaseAsync(cancellationToken);
                    createdNow = true;
                    break;
            }
        }
        else if (trace is not null && configuration[NewDatabaseVariable]?.Trim() != "1")
        {
            // R10: an existing installation without its database (DB_* removed too early, a new compose file too early).
            return Refuse("In {DataRoot} liegt eine bestehende Klarix-Installation ({Trace}), aber noch keine klarix.db, und DB_HOST ist nicht gesetzt. " +
                          "Klarix würde mit einer leeren Datenbank starten. Für die einmalige Übernahme die bisherigen PostgreSQL-Angaben " +
                          "(DB_HOST, DB_PORT, DB_NAME, DB_USER, DB_PASSWORD) wieder eintragen und neu starten. Für einen bewussten Neuanfang einmal KLARIX_NEW_DATABASE=1 setzen.",
                          location.DataRoot, trace);
        }
        else
        {
            // R11
            await CreateNewDatabaseAsync(cancellationToken);
            createdNow = true;
        }

        if (!File.Exists(location.FilePath))
            return Refuse("Die Datenbankdatei {File} fehlt nach der Übernahme.", location.FilePath);

        return await MigrateAsync(backupFirst: !createdNow, cancellationToken);
    }

    private async Task<bool> MigrateAsync(bool backupFirst, CancellationToken cancellationToken)
    {
        await ClearStaleMigrationLockAsync(cancellationToken);
        await using (var db = await contexts.CreateDbContextAsync(cancellationToken))
        {
            var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
            // A file without any applied migration holds no data (e.g. a start that stopped right after creating it).
            var holdsData = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).Any();
            // A file that held data before this start is backed up before its schema changes; no backup, no migration.
            if (pending.Count > 0 && backupFirst && holdsData && !await BackupBeforeMigrationAsync(pending, cancellationToken))
                return false;
            if (pending.Count > 0)
                _log.LogInformation("Datenbank {File} wird aktualisiert: {Count} Migration(en).", location.FilePath, pending.Count);
            await db.Database.MigrateAsync(cancellationToken);
        }

        await EnsureWalAsync(cancellationToken);
        await checkpoint.CheckpointAsync(cancellationToken);
        await importer.AfterMigrationAsync(cancellationToken);
        return true;
    }

    // EF Core's SQLite migrator takes its lock as a committed row in __EFMigrationsLock and removes it only when the migration
    // ends normally. A process that was killed in the middle of a migration (docker stop after its timeout, a power loss, the
    // out-of-memory killer) leaves the row behind, and every later start then waits for it forever, with no refusal line. This
    // start holds klarix.lock (R0), so no other process can be migrating this file: a row that is there is always stale.
    private async Task ClearStaleMigrationLockAsync(CancellationToken cancellationToken)
    {
        await using var connection = await SqliteConnections.OpenMaintenanceAsync(location.FilePath, SqliteOpenMode.ReadWrite, cancellationToken);
        var hasTable = await SqliteConnections.ScalarTextAsync(connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '" + MigrationLockTable + "';", cancellationToken);
        if (hasTable != "1") return;

        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM \"" + MigrationLockTable + "\";";
        var removed = await command.ExecuteNonQueryAsync(cancellationToken);
        if (removed > 0)
            _log.LogWarning("Die letzte Datenbank-Aktualisierung wurde offenbar unterbrochen und hat ihre Sperre ({Table}) hinterlassen. " +
                            "Die Sperre wurde entfernt, die Aktualisierung läuft jetzt neu.", MigrationLockTable);
    }

    // The copies before a migration are kept for the newest few only. The scheduled trimming does not run when this start is
    // refused, and a migration that fails the same way on every start (restart: unless-stopped) would otherwise add one full
    // copy per restart until the disk is full.
    private void TrimBackupsBeforeMigration()
    {
        try
        {
            var options = services.GetService<BackupOptions>() ?? BackupOptions.From(configuration);
            var removed = BackupRetention.Apply(location.BackupRoot, options, time.GetUtcNow().UtcDateTime);
            if (removed.Count > 0)
                _log.LogInformation("Alte Sicherungen entfernt: {Count} ({Files}).", removed.Count, string.Join(", ", removed));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning("Alte Sicherungen konnten nicht aufgeräumt werden: {Cause}.", ex.Message);
        }
    }

    /// <summary>
    /// The mandatory backup before pending migrations: a verified copy in &lt;BackupRoot&gt;/before-migration named after the
    /// first pending migration. False (with the refusal line in the log) when it could not be made.
    /// </summary>
    public async Task<bool> BackupBeforeMigrationAsync(IReadOnlyList<string> pending, CancellationToken cancellationToken = default)
    {
        var stamp = time.GetUtcNow().UtcDateTime.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var target = Path.Combine(location.BackupRoot, BeforeMigrationFolder, $"klarix-before-{pending[0]}-{stamp}.db");
        try
        {
            var backup = await SqliteBackup.CreateVerifiedAsync(location.FilePath, target, cancellationToken);
            _log.LogInformation("Sicherung angelegt und geprüft: {File} ({Megabytes} MB).", backup.Path,
                Math.Round(backup.SizeBytes / 1024d / 1024d, 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            TrimBackupsBeforeMigration();
            return true;
        }
        catch (BackupException ex)
        {
            return Refuse("Die Sicherung vor der Datenbank-Aktualisierung ({Count} Migrationen) ist fehlgeschlagen: {Cause}. Die Datenbank wurde nicht verändert.",
                pending.Count, ex.Message);
        }
    }

    // R11: a new, empty file with mode 600, created only here (the app's own connections never create one).
    private async Task CreateNewDatabaseAsync(CancellationToken cancellationToken)
    {
        SecureFiles.CreateEmpty(location.FilePath);
        await using (var connection = await SqliteConnections.OpenMaintenanceAsync(location.FilePath, SqliteOpenMode.ReadWriteCreate, cancellationToken))
            await SqliteConnections.ScalarTextAsync(connection, "PRAGMA journal_mode=WAL;", cancellationToken);
        await DatabaseMarker.New(AppVersion(), time.GetUtcNow().UtcDateTime).WriteAsync(location.MarkerPath, cancellationToken);
        _log.LogInformation("Neue Datenbank angelegt: {File}.", location.FilePath);
    }

    // journal_mode=WAL is stored in the file; checked and set at every start (a restored backup comes without it).
    private async Task EnsureWalAsync(CancellationToken cancellationToken)
    {
        await using var connection = await SqliteConnections.OpenMaintenanceAsync(location.FilePath, SqliteOpenMode.ReadWrite, cancellationToken);
        var mode = await SqliteConnections.ScalarTextAsync(connection, "PRAGMA journal_mode;", cancellationToken);
        if (string.Equals(mode, "wal", StringComparison.OrdinalIgnoreCase)) return;
        mode = await SqliteConnections.ScalarTextAsync(connection, "PRAGMA journal_mode=WAL;", cancellationToken);
        if (!string.Equals(mode, "wal", StringComparison.OrdinalIgnoreCase))
            _log.LogWarning("Die Datenbank {File} konnte nicht in den WAL-Modus geschaltet werden (journal_mode={Mode}). Liegt der Datenordner auf einem lokalen Datenträger?",
                location.FilePath, mode);
    }

    // R3: the newest migration in the file that this build does not know, or null.
    private async Task<string?> UnknownMigrationAsync(CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var known = db.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
        var applied = await db.Database.GetAppliedMigrationsAsync(cancellationToken);
        return applied.Where(id => !known.Contains(id)).OrderBy(id => id, StringComparer.Ordinal).LastOrDefault();
    }

    // Rec: the import record the move from PostgreSQL leaves in the file; only its presence and the re-import token matter here.
    private async Task<(string? Token, string Json)?> ImportRecordAsync(CancellationToken cancellationToken)
    {
        await using var connection = await SqliteConnections.OpenMaintenanceAsync(location.FilePath, SqliteOpenMode.ReadWrite, cancellationToken);
        var hasTable = await SqliteConnections.ScalarTextAsync(connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'SystemSettings';", cancellationToken);
        if (hasTable != "1") return null;

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT \"Value\" FROM \"SystemSettings\" WHERE \"Key\" = $key;";
        command.Parameters.AddWithValue("$key", ImportRecordKey);
        if (await command.ExecuteScalarAsync(cancellationToken) is not string json) return null;

        string? token = null;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("reimportToken", out var value) &&
                value.ValueKind == System.Text.Json.JsonValueKind.String)
                token = value.GetString();
        }
        catch (System.Text.Json.JsonException)
        {
            // An unreadable record still counts as "moved from PostgreSQL"; the importer reports it.
        }
        return (token, json);
    }

    // X: traces of an earlier installation in the data folder - data-protection keys, or a secrets file that this start did
    // not create (the image's entrypoint exports KLARIX_SECRETS_CREATED=1 when it writes a new one).
    private string? PreviousInstallationTrace()
    {
        var keys = Path.Combine(location.DataRoot, "keys");
        if (Directory.Exists(keys) && Directory.EnumerateFiles(keys, "key-*.xml").FirstOrDefault() is { } key)
            return "keys/" + Path.GetFileName(key);

        if (configuration[SecretsCreatedVariable]?.Trim() == "1") return null;
        foreach (var name in SecretsFiles)
            if (File.Exists(Path.Combine(location.DataRoot, name)))
                return name;
        return null;
    }

    private void LogObsoleteSettings()
    {
        if (DbProviders.ObsoleteNotice(configuration["DB_PROVIDER"]) is { } notice)
            _log.LogInformation("{Notice}", notice);
        if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection")))
            _log.LogWarning("ConnectionStrings:DefaultConnection wird nicht mehr gelesen; für die einmalige Übernahme aus PostgreSQL DB_HOST und die übrigen DB_*-Angaben setzen.");
    }

    private string AppVersion() => services.GetService<VersionService>()?.EntryVersion ?? "v0.0.0";

    private bool Refuse(string template, params object?[] args)
    {
#pragma warning disable CA2254 // the templates are constants of this class
        _log.LogCritical(RefusalPrefix + template, args);
#pragma warning restore CA2254
        return false;
    }
}
