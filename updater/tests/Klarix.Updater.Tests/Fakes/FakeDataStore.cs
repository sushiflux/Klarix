using System.Security.Cryptography;
using System.Text;
using Klarix.Updater.Database;

namespace Klarix.Updater.Tests.Fakes;

// The app's data folder and the "db" verbs of the helper container, in memory. klarix.db is a content object (rows per
// table, migrations, a schema text); a backup is a file in the fake file system with the content snapshot kept next to it.
// The verbs follow SqliteFiles: the same names, the same checks, the same order of the restore (so a stop between its
// steps can be simulated with InterruptRestore), and they refuse while the app runs (the app's lock, AppRunning).
public sealed class FakeDataStore(FakeFileSystem fs) : IDataStore
{
    public sealed class Db
    {
        public Dictionary<string, long> Rows { get; init; } = new(StringComparer.Ordinal);
        public List<string> Migrations { get; init; } = [];
        public string Schema { get; set; } = "schema-v1";
        public Db Clone() => new() { Rows = new(Rows, StringComparer.Ordinal), Migrations = [.. Migrations], Schema = Schema };
        public bool SameAs(Db other) =>
            Schema == other.Schema && Migrations.SequenceEqual(other.Migrations, StringComparer.Ordinal)
            && Rows.Count == other.Rows.Count && Rows.All(r => other.Rows.TryGetValue(r.Key, out var n) && n == r.Value);
    }

    // klarix.db (null: the file does not exist), its -wal, and what earlier restores moved aside (klarix.db.failed-<stamp>).
    public Db? Current { get; set; }
    public long WalBytes { get; set; }
    public Dictionary<string, Db> Failed { get; } = new(StringComparer.Ordinal);
    public bool RollbackTemp { get; set; }

    public long SizeBytes { get; set; } = 50L * 1024 * 1024;
    public long? DataFree { get; set; } = 20L * 1024 * 1024 * 1024;
    public string? DataFreeError { get; set; }
    public long? BackupsFree { get; set; } = 20L * 1024 * 1024 * 1024;
    public string? BackupsFreeError { get; set; }

    // True while Klarix holds its lock file (the scenario wires it to the app container's state).
    public Func<bool> AppRunning { get; set; } = () => false;
    // Changes what a backup copies (so that the verification finds a difference).
    public Action<Db>? AfterBackup { get; set; }
    // A restore stops (throws this) after the given step: 1 = copy placed as klarix.db.rollback.tmp, 2 = klarix.db moved
    // aside, 3 = the -wal moved aside. The step itself is done, as when the updater is killed right after it.
    public (int Step, Func<Exception> Error)? InterruptRestore { get; set; }

    public List<string> Calls { get; } = [];
    public List<DataStoreTarget> Targets { get; } = [];
    public Dictionary<string, Func<Exception?>> FailOn { get; } = [];
    private readonly Dictionary<string, Db> _copies = new(StringComparer.Ordinal);

    private void Call(string verb, DataStoreTarget? target, string detail = "")
    {
        Calls.Add((verb + " " + detail).TrimEnd());
        if (target is not null) Targets.Add(target);
        if (FailOn.TryGetValue(verb, out var f) && f() is { } ex) throw ex;
    }

    private static string BackupPath(string name) => "/backups/" + name;

    private void RequireStoppedApp()
    {
        if (AppRunning()) throw new DatabaseException("app_running", "klarix.lock is held by another process: Klarix is still running.");
    }

    private Db RequireDatabase() => Current ?? throw new DatabaseException("data_file_missing", "There is no klarix.db in the data folder.");

    public static string HashOf(Db db) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(db.Schema)));

    public IReadOnlyList<string> Leftovers() =>
        Failed.Keys.Concat(RollbackTemp ? [SqliteFiles.RollbackTempName] : []).Order(StringComparer.Ordinal).ToList();

    public Task<DataFileInfo> InspectAsync(DataStoreTarget target, CancellationToken ct = default)
    {
        Call("inspect", target);
        return Task.FromResult(new DataFileInfo(Current is not null, Current is null ? 0 : SizeBytes, WalBytes,
            DataFree, DataFree is null ? DataFreeError ?? "statvfs failed" : null,
            BackupsFree, BackupsFree is null ? BackupsFreeError ?? "statvfs failed" : null, Leftovers()));
    }

    public Task<Fingerprint> FingerprintAsync(DataStoreTarget target, CancellationToken ct = default)
    {
        Call("fingerprint", target);
        var db = RequireDatabase();
        RequireStoppedApp();
        return Task.FromResult(new Fingerprint(db.Migrations.ToList(), HashOf(db)));
    }

    public Task BackupAsync(DataStoreTarget target, string file, CancellationToken ct = default)
    {
        Call("backup", target, file);
        if (!BackupNames.IsCurrent(file)) throw new DatabaseException("bad_arguments");
        var db = RequireDatabase();
        RequireStoppedApp();
        var copy = db.Clone();
        AfterBackup?.Invoke(copy);
        _copies[BackupPath(file + ".tmp")] = copy;
        fs.WriteAtomic(BackupPath(file + ".tmp"), Encoding.UTF8.GetBytes("SQLite format 3 (invented copy of " + db.Schema + ")"));
        return Task.CompletedTask;
    }

    public Task<BackupCheck> VerifyAsync(DataStoreTarget target, string file, CancellationToken ct = default)
    {
        Call("verify", target, file);
        var db = RequireDatabase();
        RequireStoppedApp();
        var temp = BackupPath(file + ".tmp");
        var final = BackupPath(file);
        if (!fs.FileExists(temp) || !_copies.TryGetValue(temp, out var copy)) throw new DatabaseException("backup_missing", file + ".tmp does not exist.");
        if (fs.FileExists(final)) throw new DatabaseException("backup_exists", file + " already exists.");
        if (!copy.Migrations.SequenceEqual(db.Migrations, StringComparer.Ordinal))
            throw new DatabaseException("migrations", $"Migrations: original {db.Migrations.Count}, copy {copy.Migrations.Count}.");
        if (SqliteFiles.FirstCountDifference(db.Rows, copy.Rows) is { } difference) throw new DatabaseException("row_counts", difference);
        fs.Move(temp, final);
        _copies.Remove(temp);
        _copies[final] = copy;
        var sha = fs.Sha256Hex(final);
        fs.WriteAtomic(final + ".sha256", Encoding.UTF8.GetBytes(sha + "  " + file + "\n"));
        return Task.FromResult(new BackupCheck(db.Rows.Count, db.Rows.Values.Sum(), db.Migrations.Count, sha));
    }

    public Task<RestoreOutcome> RestoreAsync(DataStoreTarget target, string file, string stamp, CancellationToken ct = default)
    {
        Call("restore", target, file + " " + stamp);
        if (!BackupNames.IsCurrent(file) || !SqliteFiles.StampPattern().IsMatch(stamp)) throw new DatabaseException("bad_arguments");
        RequireStoppedApp();
        var final = BackupPath(file);
        if (!fs.FileExists(final) || !_copies.TryGetValue(final, out var backup)) throw new DatabaseException("backup_missing", file + " does not exist.");
        var checksum = fs.Text(final + ".sha256") ?? throw new DatabaseException("checksum_missing", file + ".sha256 does not exist.");
        var failed = SqliteFiles.FailedPrefix + stamp;

        if (Failed.ContainsKey(failed) && Current is not null) { RollbackTemp = false; return Task.FromResult(new RestoreOutcome(true, failed)); }
        if (!Failed.ContainsKey(failed) && Current is not null && WalBytes == 0 && Current.SameAs(backup))
        {
            RollbackTemp = false;
            return Task.FromResult(new RestoreOutcome(true, null));
        }

        if (!checksum.StartsWith(fs.Sha256Hex(final), StringComparison.Ordinal))
            throw new DatabaseException("checksum_mismatch", "The copy does not match " + file + ".sha256.");
        RollbackTemp = true;
        Interrupt(1);
        if (Current is not null) { Failed[failed] = Current; Current = null; }
        Interrupt(2);
        WalBytes = 0;
        Interrupt(3);
        Current = backup.Clone();
        RollbackTemp = false;
        return Task.FromResult(new RestoreOutcome(false, Failed.ContainsKey(failed) ? failed : null));
    }

    private void Interrupt(int step)
    {
        if (InterruptRestore is { } i && i.Step == step)
        {
            InterruptRestore = null;
            throw i.Error();
        }
    }

    public Task<SealOutcome> SealAsync(DataStoreTarget target, string file, CancellationToken ct = default)
    {
        Call("seal", target, file);
        var final = BackupPath(file);
        if (!fs.FileExists(final)) throw new DatabaseException("backup_missing");
        if (fs.Text(final + ".sha256") is { } existing) return Task.FromResult(new SealOutcome(true, existing[..64]));
        if (!_copies.ContainsKey(final))
        {
            fs.Move(final, final + SqliteFiles.UnverifiedSuffix);
            return Task.FromResult(new SealOutcome(false, null));
        }
        var sha = fs.Sha256Hex(final);
        fs.WriteAtomic(final + ".sha256", Encoding.UTF8.GetBytes(sha + "  " + file + "\n"));
        return Task.FromResult(new SealOutcome(true, sha));
    }

    public Task<IReadOnlyList<string>> PruneFailedAsync(DataStoreTarget target, CancellationToken ct = default)
    {
        Call("prune_failed", target);
        var removed = Leftovers();
        Failed.Clear();
        RollbackTemp = false;
        return Task.FromResult(removed);
    }

    public Task SettleLeftoverHelperAsync(string project, CancellationToken ct = default)
    {
        Call("settle", null, project);
        return Task.CompletedTask;
    }

    // A verified backup as a finished run leaves it (file, checksum, content), for tests that start after the backup step.
    public void PutVerifiedBackup(string file, Db content)
    {
        var final = BackupPath(file);
        fs.WriteAtomic(final, Encoding.UTF8.GetBytes("SQLite format 3 (invented copy of " + content.Schema + ")"));
        _copies[final] = content.Clone();
        fs.WriteAtomic(final + ".sha256", Encoding.UTF8.GetBytes(fs.Sha256Hex(final) + "  " + file + "\n"));
    }

    // Marks a file in /backups as a readable copy without writing it (a test put the bytes there itself).
    public void KnowCopy(string path, Db content) => _copies[path] = content.Clone();
}
