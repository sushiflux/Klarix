using System.Diagnostics;
using System.Globalization;
using Klarix.Api.Data.Sqlite;
using Microsoft.Data.Sqlite;

namespace Klarix.Api.Data.Postgres;

public enum ImportMode
{
    /// <summary>The move: migrates PostgreSQL if needed, writes the import record, ends with a verified file in WAL mode.</summary>
    Real,
    /// <summary>The probe ("import --probe"): never migrates PostgreSQL, writes a probe file only.</summary>
    Probe,
}

public enum ImportOutcomeKind
{
    /// <summary>The verified file is in place under the final path.</summary>
    Ready,
    /// <summary>The PostgreSQL database has no __EFMigrationsHistory: nothing to move, nothing written.</summary>
    NoKlarixData,
    /// <summary>Probe only: PostgreSQL has pending migrations; the probe stops without changing anything.</summary>
    ProbePending,
}

public sealed record ImportOutcome(ImportOutcomeKind Kind, ImportRecord? Record = null, int PendingMigrations = 0);

/// <summary>Points of the move where tests can step in (corrupt the copy, simulate a crash). Never registered in production.</summary>
public enum ImportStep
{
    Connected,
    PostgresMigrated,
    FileCreated,
    Copied,
    Verified,
    Ready,
}

public sealed class ImportHooks
{
    /// <summary>Called after each step with the path of the file being written (the temporary file, after Ready the final one).</summary>
    public Func<ImportStep, string, Task>? AfterStep { get; init; }
}

// One run of the move (steps 1-9): connect without creating, space, migration state, the pending
// PostgreSQL migrations, a new file at InitialCreate, the copy in one read-only snapshot, sqlite_sequence, the verification of
// what is in the file, then the rename to the final path. Anything that fails deletes the temporary file; nothing is published
// that was not verified. Publishing as klarix.db is the importer's job (PostgresImporter.PublishAsync).
public sealed class ImportPipeline(DatabaseLocation location, ILogger log, TimeProvider time, string appVersion, ImportHooks? hooks = null)
{
    // Room for the new file next to everything else: the file is usually smaller than PostgreSQL's database (no indexes of
    // PostgreSQL's size, no dead rows), the factor covers the worst case of a freshly vacuumed database plus SQLite's own indexes.
    public const double SpaceFactor = 1.5;
    public const long SpaceReserveBytes = 50L * 1024 * 1024;

    /// <summary>PostgreSQL migrations this run applied (also after a later failure, for the "bis auf …" addition).</summary>
    public int MigrationsRun { get; private set; }

    public async Task<ImportOutcome> RunAsync(IImportSource source, ImportMode mode, string tempPath, string finalPath,
        string? reimportToken, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var published = false;
        try
        {
            if (mode == ImportMode.Real)
                log.LogInformation("Übernahme aus PostgreSQL beginnt: Quelle {Source}, Ziel {File}. PostgreSQL wird nur gelesen und bei Bedarf auf den letzten Stand migriert.",
                    source.Settings.Display, location.FilePath);
            else
                log.LogInformation("Probelauf der Übernahme aus PostgreSQL beginnt: Quelle {Source}, Probedatei {File}. PostgreSQL wird nur gelesen und nicht migriert.",
                    source.Settings.Display, finalPath);

            await source.OpenAsync(cancellationToken);
            await StepAsync(ImportStep.Connected, tempPath);

            await CheckSpaceAsync(source, cancellationToken);

            var applied = await source.AppliedMigrationsAsync(cancellationToken);
            if (applied is null) return new ImportOutcome(ImportOutcomeKind.NoKlarixData);

            var known = source.KnownMigrations;
            var knownSet = known.ToHashSet(StringComparer.Ordinal);
            if (applied.Where(id => !knownSet.Contains(id)).OrderBy(id => id, StringComparer.Ordinal).LastOrDefault() is { } unknown)
                throw new ImportFailure($"die PostgreSQL-Datenbank stammt von einer neueren Klarix-Version (Migration {unknown} ist hier unbekannt)");

            var appliedSet = applied.ToHashSet(StringComparer.Ordinal);
            var pending = known.Count(id => !appliedSet.Contains(id));
            if (pending == 0)
            {
                log.LogInformation("PostgreSQL-Datenbank ist auf dem letzten Stand ({Migration}).", applied.Count > 0 ? applied[^1] : "ohne Migration");
            }
            else if (mode == ImportMode.Probe)
            {
                return new ImportOutcome(ImportOutcomeKind.ProbePending, PendingMigrations: pending);
            }
            else
            {
                log.LogInformation("PostgreSQL-Datenbank wird auf den letzten Stand gebracht: {Count} Migration(en) offen.", pending);
                MigrationsRun = pending;
                await source.MigrateAsync(cancellationToken);
                applied = await source.AppliedMigrationsAsync(cancellationToken)
                          ?? throw new ImportFailure("nach den PostgreSQL-Migrationen fehlt die Tabelle __EFMigrationsHistory");
            }
            await StepAsync(ImportStep.PostgresMigrated, tempPath);
            var lastMigration = applied.Count > 0 ? applied[^1] : "";

            CheckSourceSchema(await source.ColumnsAsync(cancellationToken), log);

            ImportTargetFile.Delete(tempPath);
            await ImportTargetFile.CreateAtInitialCreateAsync(tempPath, cancellationToken);
            await CheckFileSchemaAsync(tempPath, cancellationToken);
            await StepAsync(ImportStep.FileCreated, tempPath);

            var sourceSums = await CopyAsync(source, tempPath, cancellationToken);
            await StepAsync(ImportStep.Copied, tempPath);

            await VerifyAsync(tempPath, sourceSums, cancellationToken);
            await StepAsync(ImportStep.Verified, tempPath);

            var tables = sourceSums.Values.OrderBy(t => t.Table, StringComparer.Ordinal).ToList();
            var record = new ImportRecord
            {
                ImportedAt = time.GetUtcNow().UtcDateTime,
                AppVersion = appVersion,
                Source = new ImportRecordSource(source.Settings.Host, source.Settings.Port, source.Settings.Database, source.Settings.User),
                PostgresLastMigration = lastMigration,
                PostgresMigrationsRun = MigrationsRun,
                Tables = tables.Select(t => new ImportRecordTable(t.Table, t.Rows, t.Sha256)).ToList(),
                TotalRows = tables.Sum(t => t.Rows),
                TotalSha256 = ImportChecksum.Total(tables),
                DurationMs = watch.ElapsedMilliseconds,
                ReimportToken = reimportToken,
            };

            await FinishFileAsync(tempPath, mode == ImportMode.Real ? record : null, cancellationToken);
            File.Move(tempPath, finalPath, overwrite: mode == ImportMode.Real);
            published = true;
            await StepAsync(ImportStep.Ready, finalPath);
            return new ImportOutcome(ImportOutcomeKind.Ready, record with { DurationMs = watch.ElapsedMilliseconds });
        }
        catch (Exception ex) when (ex is not ImportFailure and not OperationCanceledException)
        {
            throw source.Classify(ex);
        }
        finally
        {
            // Never leave a half-written file behind. A file that reached its final path stays: it is verified, and the next
            // start publishes it (row R2).
            if (!published) DeleteQuietly(tempPath);
        }
    }

    // The cleanup must not hide the real cause; a file that cannot be deleted now is removed by the next start (row R1).
    private void DeleteQuietly(string path)
    {
        try
        {
            ImportTargetFile.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.LogWarning("Die unfertige Datei {File} konnte nicht gelöscht werden ({Cause}); der nächste Start entfernt sie.", path, ex.Message);
        }
    }

    private Task StepAsync(ImportStep step, string path) => hooks?.AfterStep?.Invoke(step, path) ?? Task.CompletedTask;

    // Step 1: pg_database_size x 1.5 + 50 MB must be free in the data folder. A size or free space that cannot be measured
    // does not stop the move; SQLite itself fails on a full disk and the temporary file is removed.
    private async Task CheckSpaceAsync(IImportSource source, CancellationToken cancellationToken)
    {
        var size = await source.DatabaseSizeBytesAsync(cancellationToken);
        if (size is not { } bytes) return;
        long free;
        try
        {
            free = new DriveInfo(location.DataRoot).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return;
        }
        var needed = (long)Math.Min(long.MaxValue / 2.0, bytes * SpaceFactor) + SpaceReserveBytes;
        if (free < needed)
            throw new ImportFailure(string.Create(CultureInfo.InvariantCulture,
                $"zu wenig Platz im Datenordner: {Math.Ceiling(needed / 1048576d):0} MB nötig, {Math.Floor(free / 1048576d):0} MB frei"));
    }

    // PostgreSQL's data types that hold a value of each kind as the app wrote it.
    private static readonly Dictionary<ColumnKind, string[]> SourceTypes = new()
    {
        [ColumnKind.Int32] = ["integer"],
        [ColumnKind.Int64] = ["bigint"],
        [ColumnKind.Bool] = ["boolean"],
        [ColumnKind.Decimal] = ["numeric"],
        [ColumnKind.String] = ["text", "character varying", "jsonb"],
        [ColumnKind.DateTime] = ["timestamp without time zone"],
        [ColumnKind.DateOnly] = ["date"],
        [ColumnKind.Guid] = ["uuid"],
        [ColumnKind.Bytes] = ["bytea"],
    };

    /// <summary>
    /// Every table and column of the import schema exists in PostgreSQL with a matching type, and PostgreSQL has no column the
    /// schema does not copy (it would be lost). Further PostgreSQL tables are only named in a warning (nothing of Klarix).
    /// </summary>
    public static void CheckSourceSchema(IReadOnlyDictionary<string, IReadOnlyList<SourceColumn>> source, ILogger? log)
    {
        foreach (var table in ImportSchema.Tables)
        {
            if (!source.TryGetValue(table.Name, out var columns))
                throw new ImportFailure($"die Tabelle {table.Name} fehlt in PostgreSQL");
            var byName = columns.ToDictionary(c => c.Name, StringComparer.Ordinal);
            foreach (var column in table.Columns)
            {
                if (!byName.TryGetValue(column.Name, out var found))
                    throw new ImportFailure($"die Spalte {table.Name}.{column.Name} gibt es nur in der neuen Datei");
                if (!SourceTypes[column.Kind].Contains(found.DataType, StringComparer.OrdinalIgnoreCase))
                    throw new ImportFailure($"die Spalte {table.Name}.{column.Name} hat in PostgreSQL den Typ {found.DataType}, erwartet {string.Join(" oder ", SourceTypes[column.Kind])}");
            }
            foreach (var extra in columns.Where(c => table.Columns.All(k => k.Name != c.Name)))
                throw new ImportFailure($"die Spalte {table.Name}.{extra.Name} gibt es nur in PostgreSQL");
        }

        var unknown = source.Keys
            .Where(name => ImportSchema.Tables.All(t => t.Name != name) && !name.StartsWith("__EFMigrations", StringComparison.Ordinal))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();
        if (unknown.Count > 0)
            log?.LogWarning("PostgreSQL enthält Tabellen, die nicht zu Klarix gehören; sie werden nicht übernommen: {Tables}.", string.Join(", ", unknown));
    }

    // The new file must have exactly the tables and columns of the import schema (InitialCreate); a mismatch is a bug of this
    // build, never a property of the user's data, but it must still stop the move rather than drop a column.
    private static async Task CheckFileSchemaAsync(string path, CancellationToken cancellationToken)
    {
        await using var connection = await ImportTargetFile.OpenAsync(path, SqliteOpenMode.ReadOnly, cancellationToken);
        var file = await ImportTargetFile.ColumnsAsync(connection, cancellationToken);
        foreach (var table in ImportSchema.Tables)
        {
            if (!file.TryGetValue(table.Name, out var columns))
                throw new ImportFailure($"die Tabelle {table.Name} fehlt in der neuen Datei");
            foreach (var column in table.Columns.Where(c => !columns.Contains(c.Name)))
                throw new ImportFailure($"die Spalte {table.Name}.{column.Name} gibt es nur in PostgreSQL");
            foreach (var extra in columns.Where(c => table.Columns.All(k => k.Name != c)))
                throw new ImportFailure($"die Spalte {table.Name}.{extra} gibt es nur in der neuen Datei");
        }
        if (file.Keys.FirstOrDefault(name => ImportSchema.Tables.All(t => t.Name != name)) is { } extraTable)
            throw new ImportFailure($"die Tabelle {extraTable} gibt es nur in der neuen Datei");
    }

    // Step 7 and 8: one read-only snapshot of PostgreSQL for all tables; one SQLite transaction per table; the PostgreSQL
    // checksum is computed from exactly the values that were written. Streamed row by row, never a whole table in memory.
    private static async Task<Dictionary<string, TableChecksum>> CopyAsync(IImportSource source, string path, CancellationToken cancellationToken)
    {
        var sums = new Dictionary<string, TableChecksum>(StringComparer.Ordinal);
        var sequences = new Dictionary<string, long>(StringComparer.Ordinal);
        await using var connection = await ImportTargetFile.OpenForCopyAsync(path, cancellationToken);
        await using (var snapshot = await source.BeginSnapshotAsync(cancellationToken))
        {
            foreach (var table in ImportSchema.CopyOrder)
            {
                using var hasher = new TableHasher(table);
                long highestId = 0;
                var keyIndex = table.Columns.ToList().FindIndex(c => c.Name == table.PrimaryKey);
                await using (var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken))
                {
                    await using var insert = ImportTargetFile.InsertCommand(connection, table);
                    insert.Transaction = transaction;
                    await foreach (var row in snapshot.ReadRowsAsync(table, cancellationToken))
                    {
                        hasher.Add(row);
                        ImportTargetFile.Bind(insert, table, row);
                        await insert.ExecuteNonQueryAsync(cancellationToken);
                        if (table.HasIntegerKey && row[keyIndex] is { } key)
                            highestId = Math.Max(highestId, Convert.ToInt64(key, CultureInfo.InvariantCulture));
                    }
                    await transaction.CommitAsync(cancellationToken);
                }
                sums[table.Name] = hasher.Finish();

                if (table.HasIntegerKey)
                {
                    var sequence = await snapshot.SequenceValueAsync(table, cancellationToken) ?? 0;
                    var mark = Math.Max(highestId, sequence);
                    if (mark > 0) sequences[table.Name] = mark;
                }
            }
        }

        await using (var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken))
        {
            foreach (var (table, value) in sequences)
            {
                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText =
                    "UPDATE sqlite_sequence SET seq = max(seq, $v) WHERE name = $t; " +
                    "INSERT INTO sqlite_sequence (name, seq) SELECT $t, $v WHERE NOT EXISTS (SELECT 1 FROM sqlite_sequence WHERE name = $t);";
                command.Parameters.AddWithValue("$t", table);
                command.Parameters.AddWithValue("$v", value);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
            await transaction.CommitAsync(cancellationToken);
        }
        return sums;
    }

    // Step 9: what counts is what is in the file, read with a new connection through the decoders.
    private async Task VerifyAsync(string path, IReadOnlyDictionary<string, TableChecksum> source, CancellationToken cancellationToken)
    {
        await using var connection = await ImportTargetFile.OpenAsync(path, SqliteOpenMode.ReadOnly, cancellationToken);
        foreach (var table in ImportSchema.Tables)
        {
            var expected = source[table.Name];
            var actual = await ImportTargetFile.ChecksumAsync(connection, table, cancellationToken);
            if (actual.Rows != expected.Rows)
                throw new ImportFailure(string.Create(CultureInfo.InvariantCulture,
                    $"Tabelle {table.Name}: {GermanCount.Rows(expected.Rows)} in PostgreSQL, {actual.Rows} in der neuen Datei"));
            if (actual.Sha256 != expected.Sha256)
                throw new ImportFailure($"Tabelle {table.Name}: der Inhalt weicht ab (Prüfsumme PostgreSQL {ImportChecksum.Short(expected.Sha256)}, neue Datei {ImportChecksum.Short(actual.Sha256)})");
            log.LogInformation("Tabelle {Table}: {Rows} übernommen und geprüft (Prüfsumme {Checksum}).",
                table.Name, GermanCount.Rows(actual.Rows), ImportChecksum.Short(actual.Sha256));
        }

        var integrity = await ImportTargetFile.FirstColumnAsync(connection, "PRAGMA integrity_check;", cancellationToken);
        if (integrity is not ["ok"])
            throw new ImportFailure($"die neue Datei hat die Prüfung nicht bestanden (integrity_check: {integrity.FirstOrDefault() ?? "keine Antwort"})");

        var violations = await ImportTargetFile.FirstColumnAsync(connection, "SELECT \"table\" FROM pragma_foreign_key_check ORDER BY \"table\";", cancellationToken);
        if (violations.Count > 0)
        {
            var first = violations[0];
            throw new ImportFailure(string.Create(CultureInfo.InvariantCulture,
                $"Fremdschlüssel verletzt in {first} ({GermanCount.Rows(violations.Count(v => v == first))})"));
        }

        var history = await ImportTargetFile.FirstColumnAsync(connection, "SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\" ORDER BY 1;", cancellationToken);
        if (history is not [ImportSchema.InitialCreateMigrationId])
            throw new ImportFailure($"die neue Datei hat einen unerwarteten Migrationsstand ({string.Join(", ", history)}), erwartet {ImportSchema.InitialCreateMigrationId}");
    }

    // The record goes into the file before it is renamed into place, so the file never exists without it. Then WAL (the mode
    // of every Klarix database), close, and the file content to the disk before the rename.
    private static async Task FinishFileAsync(string path, ImportRecord? record, CancellationToken cancellationToken)
    {
        await using (var connection = await ImportTargetFile.OpenAsync(path, SqliteOpenMode.ReadWrite, cancellationToken))
        {
            if (record is not null)
            {
                await record.WriteAsync(connection, cancellationToken);
                await ImportTargetFile.ExecuteAsync(connection, "PRAGMA journal_mode=WAL;", cancellationToken);
            }
        }
        SqliteConnections.ClearPool(path);
        SecureFiles.FlushToDisk(path);
    }

    /// <summary>Row counts and checksums of every table of the import schema as PostgreSQL holds them now (one snapshot); stops
    /// at the first table that differs from the given record when one is given.</summary>
    public static async Task<string?> FirstDifferenceAsync(IImportSource source, ImportRecord record, CancellationToken cancellationToken)
    {
        var stored = record.Tables.ToDictionary(t => t.Name, StringComparer.Ordinal);
        await using var snapshot = await source.BeginSnapshotAsync(cancellationToken);
        foreach (var table in ImportSchema.Tables)
        {
            using var hasher = new TableHasher(table);
            await foreach (var row in snapshot.ReadRowsAsync(table, cancellationToken)) hasher.Add(row);
            var now = hasher.Finish();
            if (!stored.TryGetValue(table.Name, out var then))
                return $"{table.Name}: nicht im Übernahme-Eintrag";
            if (then.Rows != now.Rows)
                return string.Create(CultureInfo.InvariantCulture, $"{table.Name}: {then.Rows} → {GermanCount.Rows(now.Rows)}");
            if (then.Sha256 != now.Sha256)
                return $"{table.Name}: anderer Inhalt";
        }
        return null;
    }
}
