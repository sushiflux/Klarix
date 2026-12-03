using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Klarix.Updater.Database;

// Names of the backups the updater writes, shared by the verbs, the rollback record and the retention.
public static partial class BackupNames
{
    // klarix-<from>-to-<target>-<yyyyMMdd-HHmmss>.db (versions without "v"): a verified copy of klarix.db (protocol 2).
    [GeneratedRegex(@"\Aklarix-[0-9.]{5,40}-to-[0-9.]{5,40}-[0-9]{8}-[0-9]{6}\.db\z", RegexOptions.CultureInvariant)]
    public static partial Regex Current();

    // The same scheme with .dump: PostgreSQL dumps of an updater of protocol 1 (the move to SQLite leaves the last ones in
    // /backups). Only the retention knows them; they are never written, checked or restored by this updater.
    [GeneratedRegex(@"\Aklarix-[0-9.]{5,40}-to-[0-9.]{5,40}-[0-9]{8}-[0-9]{6}\.dump\z", RegexOptions.CultureInvariant)]
    public static partial Regex Legacy();

    public static bool IsCurrent(string? name) => name is not null && Current().IsMatch(name);
    public static bool IsKnown(string? name) => name is not null && (Current().IsMatch(name) || Legacy().IsMatch(name));
}

// The "db" verbs on the real files: run by the helper container (Program "db ..."), with the app's data folder at /data and
// the updater's backup folder at /backups; the tests run them on temporary folders. Every verb works on fixed names only
// (klarix.db, its companions and the backup name it is given, which must match BackupNames.Current), so nothing that comes
// in as an argument can point elsewhere.
//
// While a verb reads or changes klarix.db it holds the app's lock file klarix.lock (the same exclusive lock the app takes at
// its start, A12), so it refuses to run while Klarix still runs, and Klarix cannot start while it runs.
public sealed partial class SqliteFiles(string dataDirectory, string backupDirectory)
{
    public const string DatabaseName = "klarix.db";
    public const string LockName = "klarix.lock";
    public const string RollbackTempName = "klarix.db.rollback.tmp";
    public const string FailedPrefix = "klarix.db.failed-";
    public const string UnverifiedSuffix = ".unverified";
    private const string EfHistoryTable = "__EFMigrationsHistory";

    // SQLite's companion files of a database in WAL mode: they belong to the file and are only ever moved together with it.
    public static readonly IReadOnlyList<string> Companions = ["-wal", "-shm"];

    [GeneratedRegex(@"\Aklarix\.db\.failed-[0-9]{14}(?:-wal|-shm)?\z", RegexOptions.CultureInvariant)]
    public static partial Regex FailedFilePattern();

    [GeneratedRegex(@"\A[0-9]{14}\z", RegexOptions.CultureInvariant)]
    public static partial Regex StampPattern();

    private string Db => Path.Combine(dataDirectory, DatabaseName);
    private string BackupPath(string name) => Path.Combine(backupDirectory, name);

    // ── inspect ──────────────────────────────────────────────

    // File sizes and free space only: never opens the database (Klarix runs while the pre-flight asks).
    public DataFileInfo Inspect()
    {
        var exists = File.Exists(Db);
        var (dataFree, dataError) = Free(dataDirectory);
        var (backupsFree, backupsError) = Free(backupDirectory);
        var leftovers = Directory.Exists(dataDirectory)
            ? Directory.GetFiles(dataDirectory).Select(Path.GetFileName).OfType<string>()
                .Where(n => n == RollbackTempName || FailedFilePattern().IsMatch(n)).Order(StringComparer.Ordinal).ToList()
            : [];
        return new DataFileInfo(exists, exists ? new FileInfo(Db).Length : 0, Length(Db + "-wal"), dataFree, dataError, backupsFree, backupsError, leftovers);
    }

    private static long Length(string path) => File.Exists(path) ? new FileInfo(path).Length : 0;

    // DriveInfo asks statvfs for the given folder on Linux (any folder, not only a mount point).
    private static (long?, string?) Free(string directory)
    {
        try
        {
            if (!Directory.Exists(directory)) return (null, "folder missing: " + directory);
            return (new DriveInfo(directory).AvailableFreeSpace, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return (null, ex.GetType().Name + ": " + ex.Message);
        }
    }

    // ── fingerprint ──────────────────────────────────────────

    public Fingerprint Fingerprint()
    {
        RequireDatabase();
        using var appLock = AcquireAppLock();
        using var c = Open(Db, SqliteOpenMode.ReadWrite);
        return new Fingerprint(Migrations(c), SchemaHash(c));
    }

    // SHA-256 over "type|name|tbl_name|sql" of every schema entry except SQLite's own (sqlite_*), sorted, one per line.
    internal static string SchemaHash(SqliteConnection c)
    {
        var lines = new List<string>();
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT type, name, tbl_name, sql FROM sqlite_schema WHERE substr(name, 1, 7) <> 'sqlite_'";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                lines.Add(string.Join('|', r.GetString(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? "" : r.GetString(3)));
        }
        lines.Sort(StringComparer.Ordinal);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))));
    }

    // ── backup ───────────────────────────────────────────────

    // SQLite's online backup into <name>.tmp (also the committed content of a -wal the stopped app left), switched to a
    // rollback journal so that the copy is one file, flushed to disk. The file is created private (600) before SQLite writes.
    public long Backup(string name)
    {
        RequireBackupName(name);
        RequireDatabase();
        using var appLock = AcquireAppLock();
        var temp = BackupPath(name + ".tmp");
        File.Delete(temp);
        CreatePrivate(temp);
        try
        {
            using (var source = Open(Db, SqliteOpenMode.ReadWrite))
            using (var target = Open(temp, SqliteOpenMode.ReadWrite))
            {
                source.BackupDatabase(target);
                Execute(target, "PRAGMA journal_mode=DELETE;");
            }
            FlushToDisk(temp);
            return new FileInfo(temp).Length;
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    // ── verify ───────────────────────────────────────────────

    public BackupCheck Verify(string name)
    {
        RequireBackupName(name);
        RequireDatabase();
        using var appLock = AcquireAppLock();
        var temp = BackupPath(name + ".tmp");
        var final = BackupPath(name);
        if (!File.Exists(temp)) throw new DatabaseException("backup_missing", $"{name}.tmp does not exist in the backup folder.");
        if (File.Exists(final)) throw new DatabaseException("backup_exists", $"{name} already exists in the backup folder; it is never overwritten.");

        Content copy;
        try
        {
            using var c = Open(temp, SqliteOpenMode.ReadOnly);
            var integrity = Column(c, "PRAGMA integrity_check;");
            if (integrity.Count != 1 || integrity[0] != "ok")
                throw new DatabaseException("integrity_check", "integrity_check of the copy: " + string.Join("; ", integrity.Take(10)));
            var violations = Column(c, "PRAGMA foreign_key_check;");
            if (violations.Count > 0)
                throw new DatabaseException("foreign_key_check", $"foreign_key_check of the copy found {violations.Count} violation(s), first in table {violations[0]}.");
            copy = ReadContent(c);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode is 11 or 26)
        {
            // SQLITE_CORRUPT / SQLITE_NOTADB while the copy is read: damaged, whatever integrity_check got to say.
            throw new DatabaseException("integrity_check", "The copy cannot be read: " + ex.Message);
        }
        Content original;
        using (var c = Open(Db, SqliteOpenMode.ReadWrite)) original = ReadContent(c);

        if (!copy.Migrations.SequenceEqual(original.Migrations, StringComparer.Ordinal))
            throw new DatabaseException("migrations", $"Migrations: original {original.Migrations.Count}, copy {copy.Migrations.Count}.");
        if (FirstCountDifference(original.Rows, copy.Rows) is { } difference)
            throw new DatabaseException("row_counts", difference);

        File.Move(temp, final, overwrite: false);
        var sha = Sha256(final);
        WriteChecksum(final, name, sha);
        return new BackupCheck(original.Rows.Count, original.Rows.Values.Sum(), original.Migrations.Count, sha);
    }

    public static string? FirstCountDifference(IReadOnlyDictionary<string, long> original, IReadOnlyDictionary<string, long> copy)
    {
        foreach (var table in original.Keys.Union(copy.Keys).OrderBy(k => k, StringComparer.Ordinal))
        {
            var x = original.TryGetValue(table, out var a) ? a : -1;
            var y = copy.TryGetValue(table, out var b) ? b : -1;
            if (x != y) return $"Table {table}: original {(x < 0 ? "missing" : x)}, copy {(y < 0 ? "missing" : y)}.";
        }
        return null;
    }

    // ── restore ──────────────────────────────────────────────

    // Puts the verified backup back as klarix.db. The order makes every point safe to repeat (and the recovery repeats it
    // after a stop of the updater at any point):
    //   1. copy the backup to klarix.db.rollback.tmp (private, flushed) and compare it with <name>.sha256;
    //   2. move klarix.db to klarix.db.failed-<stamp>, then its -wal and -shm next to it. The main file goes first: should
    //      Klarix be started by hand in between, it refuses to start without klarix.db (its marker says there was one)
    //      instead of opening klarix.db without its WAL;
    //   3. rename klarix.db.rollback.tmp to klarix.db.
    // klarix.db.failed-<stamp> marks that step 2 of THIS rollback happened (the stamp is the run's start): if it exists and
    // klarix.db exists, the restore is complete, whatever the old version wrote since it was started again. Repeating the
    // restore then would throw that away.
    public RestoreOutcome Restore(string name, string stamp)
    {
        RequireBackupName(name);
        if (!StampPattern().IsMatch(stamp)) throw new DatabaseException("bad_arguments", "The stamp must be 14 digits (yyyyMMddHHmmss).");
        using var appLock = AcquireAppLock();
        var backup = BackupPath(name);
        if (!File.Exists(backup)) throw new DatabaseException("backup_missing", $"{name} does not exist in the backup folder.");
        var expected = ReadChecksum(backup + ".sha256", name);
        var failed = Path.Combine(dataDirectory, FailedPrefix + stamp);
        var temp = Path.Combine(dataDirectory, RollbackTempName);

        if (File.Exists(failed) && File.Exists(Db))
        {
            File.Delete(temp);
            return new RestoreOutcome(true, Path.GetFileName(failed));
        }
        if (!File.Exists(failed) && File.Exists(Db) && !File.Exists(Db + "-wal") && Sha256(Db) == expected)
        {
            // Nothing was there to move away when this restore ran before (or klarix.db is the backup for another reason).
            File.Delete(temp);
            return new RestoreOutcome(true, null);
        }

        File.Delete(temp);
        CopyPrivate(backup, temp);
        if (Sha256(temp) != expected)
        {
            File.Delete(temp);
            throw new DatabaseException("checksum_mismatch", $"The copy of {name} does not match {name}.sha256; the backup file is damaged.");
        }

        if (File.Exists(Db)) File.Move(Db, failed, overwrite: false);
        foreach (var companion in Companions)
        {
            if (!File.Exists(Db + companion)) continue;
            if (File.Exists(failed + companion))
                throw new DatabaseException("unexpected_state",
                    $"Both {DatabaseName}{companion} and {Path.GetFileName(failed)}{companion} exist; nothing was renamed. Check the data folder by hand.");
            File.Move(Db + companion, failed + companion, overwrite: false);
        }
        File.Move(temp, Db, overwrite: false);
        return new RestoreOutcome(false, File.Exists(failed) ? Path.GetFileName(failed) : null);
    }

    // ── seal ─────────────────────────────────────────────────

    // A backup with its final name but without <name>.sha256: the verification had passed (the final name is given only
    // after every check), the updater stopped before the checksum. Readable: the checksum is added. Not readable: renamed to
    // <name>.unverified, so that it never looks like a verified backup.
    public SealOutcome Seal(string name)
    {
        RequireBackupName(name);
        var final = BackupPath(name);
        if (!File.Exists(final)) throw new DatabaseException("backup_missing", $"{name} does not exist in the backup folder.");
        if (File.Exists(final + ".sha256")) return new SealOutcome(true, ReadChecksum(final + ".sha256", name));

        bool readable;
        try
        {
            using var c = Open(final, SqliteOpenMode.ReadOnly);
            var integrity = Column(c, "PRAGMA integrity_check;");
            readable = integrity.Count == 1 && integrity[0] == "ok" && Column(c, "PRAGMA foreign_key_check;").Count == 0;
        }
        catch (SqliteException) { readable = false; }

        if (!readable)
        {
            File.Move(final, final + UnverifiedSuffix, overwrite: false);
            return new SealOutcome(false, null);
        }
        var sha = Sha256(final);
        WriteChecksum(final, name, sha);
        return new SealOutcome(true, sha);
    }

    // ── prune-failed ─────────────────────────────────────────

    // After a successful update: the states of failed versions (klarix.db.failed-<stamp> with -wal, -shm) and a left-over
    // restore copy. Klarix runs meanwhile and never uses these names. Nothing else in the data folder is touched.
    public IReadOnlyList<string> PruneFailed()
    {
        var removed = new List<string>();
        if (!Directory.Exists(dataDirectory)) return removed;
        foreach (var file in Directory.GetFiles(dataDirectory).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file);
            if (name != RollbackTempName && !FailedFilePattern().IsMatch(name)) continue;
            File.Delete(file);
            removed.Add(name);
        }
        return removed;
    }

    // ── helpers ──────────────────────────────────────────────

    private sealed record Content(IReadOnlyList<string> Migrations, IReadOnlyDictionary<string, long> Rows);

    private static Content ReadContent(SqliteConnection c)
    {
        var tables = Column(c, "SELECT name FROM sqlite_schema WHERE type = 'table' AND substr(name, 1, 7) <> 'sqlite_' ORDER BY name;");
        var rows = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var table in tables)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT count(*) FROM " + Quote(table) + ";";
            rows[table] = Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
        return new Content(Migrations(c), rows);
    }

    private static List<string> Migrations(SqliteConnection c)
    {
        var present = Column(c, $"SELECT name FROM sqlite_schema WHERE type = 'table' AND name = '{EfHistoryTable}';").Count > 0;
        return present ? Column(c, $"SELECT MigrationId FROM {Quote(EfHistoryTable)} ORDER BY MigrationId;") : [];
    }

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    // The first column of every row as text.
    private static List<string> Column(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        var values = new List<string>();
        while (r.Read()) values.Add(r.IsDBNull(0) ? "" : Convert.ToString(r.GetValue(0), CultureInfo.InvariantCulture) ?? "");
        return values;
    }

    private static void Execute(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    // No pool: every handle is closed when the verb ends, and with it the lock on the file.
    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var cs = new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false, DefaultTimeout = 60 };
        var c = new SqliteConnection(cs.ToString());
        try
        {
            c.Open();
            Execute(c, "PRAGMA busy_timeout=10000;");
            return c;
        }
        catch
        {
            c.Dispose();
            throw;
        }
    }

    private void RequireDatabase()
    {
        if (!File.Exists(Db)) throw new DatabaseException("data_file_missing", $"There is no {DatabaseName} in the data folder.");
    }

    private static void RequireBackupName(string name)
    {
        if (!BackupNames.IsCurrent(name)) throw new DatabaseException("bad_arguments", "Not a backup name of the updater.");
    }

    // The app's own exclusive lock (flock on Linux, the sharing mode on Windows), held for the whole verb.
    private FileStream AcquireAppLock()
    {
        var path = Path.Combine(dataDirectory, LockName);
        var options = new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        try
        {
            return new FileStream(path, options);
        }
        catch (IOException ex) when (File.Exists(path))
        {
            throw new DatabaseException("app_running", $"{LockName} is held by another process: Klarix (or another tool on its data folder) is still running. {ex.Message}");
        }
    }

    private static void CreatePrivate(string path)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using var _ = new FileStream(path, options);
    }

    private static void CopyPrivate(string source, string destination)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, BufferSize = 1 << 16 };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        try
        {
            using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
            using var output = new FileStream(destination, options);
            input.CopyTo(output);
            output.Flush(flushToDisk: true);
        }
        catch
        {
            File.Delete(destination);
            throw;
        }
    }

    private static void FlushToDisk(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        stream.Flush(flushToDisk: true);
    }

    public static string Sha256(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    // "<sha>  <name>\n" (sha256sum format), written through a hidden temporary file in the same folder and renamed, so a
    // reader never sees half a checksum. BackupRepair knows the name of that temporary file.
    private static void WriteChecksum(string final, string name, string sha)
    {
        var path = final + ".sha256";
        var temp = Path.Combine(Path.GetDirectoryName(path) ?? ".",
            "." + Path.GetFileName(path) + "." + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)) + ".tmp");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        try
        {
            using (var stream = new FileStream(temp, options))
            {
                stream.Write(Encoding.UTF8.GetBytes(sha + "  " + name + "\n"));
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    private static string ReadChecksum(string path, string name)
    {
        if (!File.Exists(path)) throw new DatabaseException("checksum_missing", $"{name}.sha256 does not exist; an unverified backup is never restored.");
        var text = File.ReadAllText(path, Encoding.UTF8);
        var sha = text.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        if (sha.Length != 64 || !sha.All(char.IsAsciiHexDigitLower))
            throw new DatabaseException("checksum_missing", $"{name}.sha256 does not hold a SHA-256 checksum.");
        return sha;
    }
}
