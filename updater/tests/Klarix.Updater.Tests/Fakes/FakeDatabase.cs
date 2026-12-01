using System.Text;
using Klarix.Updater.Database;

namespace Klarix.Updater.Tests.Fakes;

// A PostgreSQL server in memory: databases with row counts per table, a migration list and a schema text.
// A dump is a snapshot kept next to the file the fake file system holds; a restore copies it back.
public sealed class FakeDatabase(FakeFileSystem fs) : IDatabase
{
    public sealed class Db
    {
        public Dictionary<string, long> Rows { get; init; } = new(StringComparer.Ordinal);
        public List<string> Migrations { get; init; } = [];
        public string Schema { get; set; } = "schema-v1";
        public Db Clone() => new() { Rows = new(Rows, StringComparer.Ordinal), Migrations = [.. Migrations], Schema = Schema };
    }

    public Dictionary<string, Db> Dbs { get; } = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Db> _dumps = new(StringComparer.Ordinal);
    public List<string> Calls { get; } = [];
    public Dictionary<string, Func<Exception?>> FailOn { get; } = [];
    public int ServerMajor { get; set; } = 19;
    public int ClientMajor { get; set; } = 19;
    public bool CanCreate { get; set; } = true;
    public long SizeBytes { get; set; } = 50L * 1024 * 1024;
    // Changes what a restore produces (to make the verification fail).
    public Action<Db>? AfterRestore { get; set; }

    private void Call(string name, string detail)
    {
        Calls.Add(name + " " + detail);
        if (FailOn.TryGetValue(name, out var f) && f() is { } ex) throw ex;
    }

    private Db Get(string db) => Dbs.TryGetValue(db, out var d) ? d : throw new DatabaseException("psql_exit_2", $"database \"{db}\" does not exist");

    public Task<DatabaseInfo> InspectAsync(string database, CancellationToken ct = default)
    {
        Call("inspect", database);
        Get(database);
        return Task.FromResult(new DatabaseInfo(ServerMajor, ClientMajor, CanCreate, "klarix", SizeBytes));
    }

    public Task<Fingerprint> FingerprintAsync(string database, CancellationToken ct = default)
    {
        Call("fingerprint", database);
        var d = Get(database);
        return Task.FromResult(new Fingerprint(d.Migrations.ToList(), "hash-" + d.Schema.PadRight(16, '0')));
    }

    public Task DumpAsync(string database, string file, CancellationToken ct = default)
    {
        Call("dump", database);
        _dumps[FakeFileSystem.N(file)] = Get(database).Clone();
        fs.WriteAtomic(file, Encoding.UTF8.GetBytes("PGDMP fake dump of " + database));
        return Task.CompletedTask;
    }

    public Task<int> ListDumpAsync(string file, CancellationToken ct = default)
    {
        Call("list", file);
        return Task.FromResult(_dumps.ContainsKey(FakeFileSystem.N(file)) ? 42 : throw new DatabaseException("pg_restore_exit_1", "input file is not a valid archive"));
    }

    public Task<bool> ExistsAsync(string database, CancellationToken ct = default)
    {
        Call("exists", database);
        return Task.FromResult(Dbs.ContainsKey(database));
    }

    public Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken ct = default)
    {
        Call("list_dbs", "");
        return Task.FromResult<IReadOnlyList<string>>(Dbs.Keys.Order(StringComparer.Ordinal).ToList());
    }

    public Task DropAsync(string database, CancellationToken ct = default)
    {
        Call("drop", database);
        Dbs.Remove(database);
        return Task.CompletedTask;
    }

    public Task CreateLikeAsync(string database, string like, CancellationToken ct = default)
    {
        Call("create", database);
        Get(like);
        if (Dbs.ContainsKey(database)) throw new DatabaseException("psql_exit_1", "already exists");
        Dbs[database] = new Db { Schema = "" };
        return Task.CompletedTask;
    }

    public Task RestoreAsync(string file, string database, CancellationToken ct = default)
    {
        Call("restore", database);
        if (!_dumps.TryGetValue(FakeFileSystem.N(file), out var snapshot)) throw new DatabaseException("pg_restore_exit_1", "no dump");
        var copy = snapshot.Clone();
        AfterRestore?.Invoke(copy);
        Dbs[database] = copy;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyDictionary<string, long>> RowCountsAsync(string database, CancellationToken ct = default)
    {
        Call("rowcounts", database);
        return Task.FromResult<IReadOnlyDictionary<string, long>>(new Dictionary<string, long>(Get(database).Rows));
    }

    public Task SwapAsync(string database, string replacement, string archiveAs, CancellationToken ct = default)
    {
        Call("swap", database + " " + replacement + " " + archiveAs);
        if (!Dbs.ContainsKey(replacement)) throw new DatabaseException("replacement_missing");
        if (Dbs.Remove(database, out var current)) Dbs[archiveAs] = current;
        Dbs[database] = Dbs[replacement];
        Dbs.Remove(replacement);
        return Task.CompletedTask;
    }
}
