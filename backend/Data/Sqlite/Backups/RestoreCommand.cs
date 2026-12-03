using Klarix.Api.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Data.Sqlite.Backups;

// The command "restore <file>": puts a backup in place of klarix.db while Klarix is NOT running.
// Everything that can go wrong is found before the first change: the backup is copied next to the database, checked there
// (integrity, foreign keys, migration history, checksum file) and only then does the destructive part start - save the current
// state, remove the old -wal and -shm (a leftover -wal next to a replaced file destroys it), rename the checked copy into
// place. The current state is never deleted, only moved to before-restore. Output is German and goes to the given writers;
// exit code 0 restored, 1 refused or failed.
public static class RestoreCommand
{
    public const string TempSuffix = ".restore.tmp";

    public static async Task<int> RunAsync(string[] args, DatabaseLocation location, TextWriter output, TextWriter error,
        TimeProvider? time = null, CancellationToken cancellationToken = default)
    {
        time ??= TimeProvider.System;
        void Say(string text) => output.WriteLine("[Klarix] " + text);
        int Refuse(string text)
        {
            error.WriteLine("[Klarix] " + text);
            return 1;
        }

        if (args.Length != 1 || string.IsNullOrWhiteSpace(args[0]))
        {
            error.WriteLine("[Klarix] Aufruf: restore <Datei>   (Name einer Sicherung oder absoluter Pfad)");
            var known = BackupKinds.All.SelectMany(k => BackupFiles.Enumerate(location.BackupRoot, k))
                .OrderByDescending(b => b.CreatedAt).Take(20).ToList();
            error.WriteLine(known.Count == 0
                ? $"[Klarix] In {location.BackupRoot} liegen keine Sicherungen."
                : $"[Klarix] Vorhandene Sicherungen in {location.BackupRoot} (die neuesten {known.Count}):");
            foreach (var b in known) error.WriteLine($"[Klarix]   {Path.GetRelativePath(location.BackupRoot, b.Path)}");
            return 1;
        }

        var temp = location.FilePath + TempSuffix;
        using var instanceLock = new SingleInstanceLock(location);
        try
        {
            if (!instanceLock.TryAcquire())
                return Refuse("Klarix läuft noch (Sperrdatei klarix.lock belegt). Zuerst Klarix beenden, dann erneut wiederherstellen.");

            var source = Resolve(args[0].Trim(), location);
            if (source is null)
                return Refuse($"Die Sicherung {args[0].Trim()} wurde nicht gefunden (gesucht in {location.BackupRoot} und seinen Unterordnern). Der Aufruf ohne Namen listet die vorhandenen auf.");
            if (!File.Exists(source))
                return Refuse($"Die Sicherung {source} wurde nicht gefunden.");
            if (SamePath(source, location.FilePath))
                return Refuse("Die Sicherung ist die laufende Datenbank selbst; so lässt sich nichts wiederherstellen.");
            if (File.Exists(source + "-wal") && new FileInfo(source + "-wal").Length > 0)
                return Refuse($"Neben {source} liegt eine -wal-Datei. Eine Sicherung ist eine einzelne Datei; das hier ist eine Kopie einer laufenden Datenbank und nicht verlässlich. Eine Sicherung aus dem Ordner backups verwenden.");

            // A verified import from PostgreSQL that was not put in place yet is published by the next start before anything else,
            // in place of the database restored here (the restored file would be moved aside). The operator decides what happens
            // to it; nothing is deleted or moved here.
            if (File.Exists(location.ImportReadyPath))
                return Refuse($"Neben der Datenbank liegt {Path.GetFileName(location.ImportReadyPath)}: eine geprüfte, aber noch nicht eingesetzte Übernahme aus PostgreSQL. " +
                              "Der nächste Start würde sie anstelle der wiederhergestellten Sicherung einsetzen. Entweder Klarix einmal starten, damit die Übernahme abgeschlossen wird, " +
                              "oder die Datei an einen anderen Ort verschieben, wenn sie nicht mehr gebraucht wird, und dann erneut wiederherstellen. Die Datenbank wurde nicht verändert.");

            // 1. Check the backup on a copy of it; the original is only read.
            Say($"Die Sicherung {source} wird geprüft ...");
            if (await ChecksumMismatchAsync(source, cancellationToken) is { } mismatch) return Refuse(mismatch);

            Directory.CreateDirectory(location.DataRoot);
            SecureFiles.DeleteExisting(temp, temp + "-journal", temp + "-wal", temp + "-shm");
            SecureFiles.CreateEmpty(temp);
            await using (var from = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            await using (var to = SecureFiles.Open(temp, FileMode.Open))
            {
                await from.CopyToAsync(to, cancellationToken);
                to.Flush(flushToDisk: true);
            }

            try
            {
                await SqliteBackup.VerifyAsync(temp, cancellationToken);
            }
            catch (BackupException ex)
            {
                SecureFiles.DeleteExisting(temp, temp + "-journal", temp + "-wal", temp + "-shm");
                return Refuse($"Die Sicherung ist nicht brauchbar: {ex.Message}. Die Datenbank wurde nicht verändert.");
            }

            if (await ForeignSchemaObjects.FindAsync(temp, SqliteOpenMode.ReadOnly, cancellationToken) is { Count: > 0 } foreign)
            {
                SecureFiles.DeleteExisting(temp, temp + "-journal", temp + "-wal", temp + "-shm");
                return Refuse($"Die Sicherung {source} enthält Datenbank-Objekte, die Klarix nie anlegt ({string.Join(", ", foreign)}). " +
                              "Sie stammt nicht unverändert aus Klarix und wird nicht eingespielt. Die Datenbank wurde nicht verändert.");
            }

            var (applied, pending, unknown) = await MigrationsAsync(temp, cancellationToken);
            if (unknown is not null)
            {
                SecureFiles.DeleteExisting(temp, temp + "-journal", temp + "-wal", temp + "-shm");
                return Refuse($"Die Sicherung {source} stammt von einer neueren Klarix-Version (Migration {unknown} ist hier unbekannt). " +
                              "Mit der neueren Version wiederherstellen oder eine ältere Sicherung wählen. Die Datenbank wurde nicht verändert.");
            }
            SecureFiles.DeleteExisting(temp + "-journal", temp + "-wal", temp + "-shm");

            // 2. Save the current state. From here on the database is replaced.
            var stamp = BackupKinds.Stamp(time.GetUtcNow().UtcDateTime);
            var saved = await SaveCurrentStateAsync(location, stamp, Say, cancellationToken);
            if (saved.Failed is not null) return Refuse(saved.Failed);

            // 3. Replace. -wal and -shm go first: a stale -wal next to the restored file would be applied to it.
            SqliteConnections.ClearPool(location.FilePath);
            SecureFiles.DeleteExisting(location.WalPath, location.ShmPath);
            SecureFiles.FlushToDisk(temp);
            File.Move(temp, location.FilePath, overwrite: true);

            Say($"Wiederhergestellt: {Path.GetFileName(source)} -> {location.FilePath}");
            foreach (var (table, rows) in await CountsAsync(location.FilePath, cancellationToken))
                Say($"  {table}: {GermanCount.Rows(rows)}");
            if (pending > 0)
                Say($"Die Sicherung ist {pending} Migration(en) älter als diese Version ({applied} angewendet); der nächste Start aktualisiert sie, mit einer Sicherung davor.");
            Say("Klarix kann jetzt wieder gestartet werden.");
            return 0;
        }
        catch (OperationCanceledException)
        {
            SecureFiles.DeleteExisting(temp, temp + "-journal", temp + "-wal", temp + "-shm");
            return Refuse("Abgebrochen. Die Datenbank wurde nicht verändert.");
        }
        catch (Exception ex)
        {
            var errorId = ApiError.NewErrorId();
            try { SecureFiles.DeleteExisting(temp, temp + "-journal", temp + "-wal", temp + "-shm"); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { /* best effort */ }
            return Refuse($"Die Wiederherstellung ist fehlgeschlagen: {ex.Message} (Fehler-ID {errorId}). Falls schon etwas verändert wurde, liegt der bisherige Stand in {Path.Combine(location.BackupRoot, BackupKinds.BeforeRestoreFolder)}.");
        }
    }

    // A name is searched in the backup root and everything below it; an absolute or root-relative path is taken as it is.
    private static string? Resolve(string argument, DatabaseLocation location)
    {
        if (Path.IsPathRooted(argument)) return Path.GetFullPath(argument);
        var direct = Path.GetFullPath(Path.Combine(location.BackupRoot, argument));
        if (File.Exists(direct)) return direct;
        if (!Directory.Exists(location.BackupRoot) || argument.IndexOfAny(['/', '\\', '*', '?']) >= 0) return null;
        var matches = Directory.EnumerateFiles(location.BackupRoot, argument, SearchOption.AllDirectories)
            .OrderByDescending(File.GetLastWriteTimeUtc).ToList();
        return matches.FirstOrDefault();
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    // The "sha256sum" file next to a backup, when there is one, must match the file.
    private static async Task<string?> ChecksumMismatchAsync(string source, CancellationToken cancellationToken)
    {
        var sidecar = source + ".sha256";
        if (!File.Exists(sidecar)) return null;
        var expected = (await File.ReadAllTextAsync(sidecar, cancellationToken)).Trim().Split(' ', 2)[0].ToLowerInvariant();
        var actual = await SqliteBackup.Sha256Async(source, cancellationToken);
        return actual == expected
            ? null
            : $"Die Prüfsumme von {source} stimmt nicht mit {Path.GetFileName(sidecar)} überein: die Sicherung wurde verändert oder ist beschädigt. Die Datenbank wurde nicht verändert.";
    }

    // Migrations of the backup against the ones this build knows. Unknown = from a newer version; pending = this version is newer.
    private static async Task<(int Applied, int Pending, string? Unknown)> MigrationsAsync(string file, CancellationToken cancellationToken)
    {
        await using var context = new SqliteAppDbContext(new DbContextOptionsBuilder<SqliteAppDbContext>().UseSqlite("Data Source=:memory:").Options);
        var known = context.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);

        await using var connection = new SqliteConnection(SqliteConnections.Maintenance(file, SqliteOpenMode.ReadOnly));
        await connection.OpenAsync(cancellationToken);
        var applied = await SqliteConnections.RowsAsync(connection, "SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\";", cancellationToken);
        var unknown = applied.Where(id => !known.Contains(id)).OrderBy(id => id, StringComparer.Ordinal).LastOrDefault();
        return (applied.Count, known.Count(id => !applied.Contains(id)), unknown);
    }

    private sealed record Saved(string? Failed);

    // The current state goes to before-restore as a verified backup. If it cannot be backed up (it is the damaged database
    // that is being replaced, quite possibly), its files are moved there unchanged instead: nothing is ever deleted.
    private static async Task<Saved> SaveCurrentStateAsync(DatabaseLocation location, string stamp, Action<string> say, CancellationToken cancellationToken)
    {
        if (!File.Exists(location.FilePath))
        {
            say("Es gibt keine aktuelle Datenbank; nichts zu sichern.");
            return new Saved(null);
        }

        var folder = BackupKind.BeforeRestore.Folder(location.BackupRoot);
        var target = Path.Combine(folder, $"klarix-before-restore-{stamp}.db");
        try
        {
            var backup = await SqliteBackup.CreateVerifiedAsync(location.FilePath, target, cancellationToken);
            say($"Der bisherige Stand wurde gesichert: {backup.Path} ({BackupFiles.Megabytes(backup.SizeBytes)} MB).");
            return new Saved(null);
        }
        catch (BackupException ex) when (ex.Code == ErrorCodes.BackupFailed)
        {
            // Not usable as a backup (damaged, or an empty file of an aborted start): keep the files as they are.
            SecureFiles.CreateFolder(folder);
            SqliteConnections.ClearPool(location.FilePath);
            var moved = target + ".unchecked";
            MoveStateAside(location, moved);
            say($"Der bisherige Stand ließ sich nicht als Sicherung prüfen ({ex.Message}); seine Dateien liegen unverändert unter {moved}.");
            return new Saved(null);
        }
        catch (BackupException ex)
        {
            return new Saved($"Der bisherige Stand konnte nicht gesichert werden: {ex.Message}. Die Datenbank wurde nicht verändert.");
        }
    }

    /// <summary>
    /// Moves klarix.db and its -wal and -shm to <paramref name="moved"/> (+ "-wal", "-shm"). The companions go first and the
    /// database last (like PostgresImporter.MoveGroup): the -wal may hold the newest committed transactions, so it must never be
    /// left behind alone when the database file is already gone. If a step fails, what was moved is put back, and the error
    /// goes on with the database still in place.
    /// </summary>
    public static void MoveStateAside(DatabaseLocation location, string moved)
    {
        var steps = new List<(string From, string To)>
        {
            (location.ShmPath, moved + "-shm"),
            (location.WalPath, moved + "-wal"),
            (location.FilePath, moved),
        };
        var done = new List<(string From, string To)>();
        try
        {
            foreach (var step in steps)
            {
                if (!File.Exists(step.From)) continue;
                File.Move(step.From, step.To);
                done.Add(step);
            }
        }
        catch
        {
            foreach (var (from, to) in Enumerable.Reverse(done))
            {
                try { File.Move(to, from); }
                catch (Exception undo) when (undo is IOException or UnauthorizedAccessException) { /* the file stays under its new name */ }
            }
            throw;
        }
    }

    private static async Task<List<(string Table, long Rows)>> CountsAsync(string file, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(SqliteConnections.Maintenance(file, SqliteOpenMode.ReadOnly));
        await connection.OpenAsync(cancellationToken);
        var tables = await SqliteConnections.RowsAsync(connection,
            ContentChecksum.TablesSql, cancellationToken);
        var counts = new List<(string, long)>();
        foreach (var table in tables)
        {
            var rows = await SqliteConnections.ScalarTextAsync(connection, $"SELECT COUNT(*) FROM \"{table.Replace("\"", "\"\"", StringComparison.Ordinal)}\";", cancellationToken);
            counts.Add((table, long.Parse(rows ?? "0", System.Globalization.CultureInfo.InvariantCulture)));
        }
        return counts;
    }
}
