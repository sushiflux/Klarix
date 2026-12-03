using System.Runtime.CompilerServices;
using Klarix.Api.Data;
using Klarix.Api.Data.Postgres;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Tests.Sqlite;
using Klarix.Api.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Klarix.Api.Tests.Import;

// An in-memory stand-in for the PostgreSQL database of an old installation. Rows are object?[] in the column order of the
// import schema, values of the CLR type of each kind (exactly what PostgresSource hands over). The instance is shared between
// starts, so a test can change "PostgreSQL" between two starts.
public sealed class FakeSource : IImportSource
{
    public const string Host = "pg.example.net";
    public const string Database = "klarix";
    public const string User = "klarix";

    public static readonly IReadOnlyList<string> AllMigrations = ["20260101000000_First", "20260201000000_Second"];

    public ImportSourceSettings Settings { get; set; } = new(Host, ImportSourceSettings.DefaultPort, Database, User, "");
    public Dictionary<string, List<object?[]>> Rows { get; } = ImportSchema.Tables.ToDictionary(t => t.Name, _ => new List<object?[]>());
    public Dictionary<string, long> Sequences { get; } = [];
    public List<string>? Applied { get; set; } = [.. AllMigrations];
    public List<string> Known { get; set; } = [.. AllMigrations];
    public Dictionary<string, IReadOnlyList<SourceColumn>> Columns { get; } = DefaultColumns();
    public long? SizeBytes { get; set; } = 1_000_000;
    public Func<Exception>? OpenError { get; set; }
    public Func<ImportTable, Exception?>? ReadError { get; set; }
    public int MigrateCalls { get; private set; }
    public List<ImportPurpose> Purposes { get; } = [];

    IReadOnlyList<string> IImportSource.KnownMigrations => Known;

    public Task OpenAsync(CancellationToken cancellationToken) =>
        OpenError is { } error ? throw error() : Task.CompletedTask;

    public Task<long?> DatabaseSizeBytesAsync(CancellationToken cancellationToken) => Task.FromResult(SizeBytes);

    public Task<IReadOnlyList<string>?> AppliedMigrationsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>?>(Applied?.Order(StringComparer.Ordinal).ToList());

    public Task MigrateAsync(CancellationToken cancellationToken)
    {
        MigrateCalls++;
        Applied = [.. Known];
        return Task.CompletedTask;
    }

    public Task<IReadOnlyDictionary<string, IReadOnlyList<SourceColumn>>> ColumnsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<SourceColumn>>>(Columns);

    public Task<IImportSnapshot> BeginSnapshotAsync(CancellationToken cancellationToken) => Task.FromResult<IImportSnapshot>(new Snapshot(this));

    public ImportFailure Classify(Exception exception) => new(exception.Message, inner: exception);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public static ImportFailure Unreachable() => new("PostgreSQL ist nicht erreichbar (Connection refused)") { IsConnectionProblem = true };

    // What PostgreSQL's information_schema reports for the frozen schema.
    public static Dictionary<string, IReadOnlyList<SourceColumn>> DefaultColumns() => ImportSchema.Tables.ToDictionary(
        t => t.Name,
        t => (IReadOnlyList<SourceColumn>)t.Columns.Select(c => new SourceColumn(c.Name, c.Kind switch
        {
            ColumnKind.Int32 => "integer",
            ColumnKind.Int64 => "bigint",
            ColumnKind.Bool => "boolean",
            ColumnKind.Decimal => "numeric",
            ColumnKind.String => "text",
            ColumnKind.DateTime => "timestamp without time zone",
            ColumnKind.DateOnly => "date",
            ColumnKind.Guid => "uuid",
            _ => "bytea",
        })).ToList(),
        StringComparer.Ordinal);

    /// <summary>Adds a row; columns not given get a neutral value (null when nullable).</summary>
    public object?[] Add(string table, params (string Column, object? Value)[] values)
    {
        var row = Row(table, values);
        Rows[table].Add(row);
        return row;
    }

    public static object?[] Row(string table, params (string Column, object? Value)[] values)
    {
        var schema = ImportSchema.Table(table);
        var row = schema.Columns.Select(c => c.Nullable ? null : Neutral(c.Kind)).ToArray();
        foreach (var (column, value) in values)
        {
            var index = schema.Columns.ToList().FindIndex(c => c.Name == column);
            Assert.True(index >= 0, $"{table}.{column} is not in the import schema");
            row[index] = value;
        }
        return row;
    }

    private static object Neutral(ColumnKind kind) => kind switch
    {
        ColumnKind.Int32 => 0,
        ColumnKind.Int64 => 0L,
        ColumnKind.Bool => false,
        ColumnKind.Decimal => 0m,
        ColumnKind.String => "",
        ColumnKind.DateTime => new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Unspecified),
        ColumnKind.DateOnly => new DateOnly(2026, 1, 2),
        ColumnKind.Guid => Guid.Empty,
        _ => Array.Empty<byte>(),
    };

    private sealed class Snapshot(FakeSource source) : IImportSnapshot
    {
        public async IAsyncEnumerable<object?[]> ReadRowsAsync(ImportTable table, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            if (source.ReadError?.Invoke(table) is { } error) throw error;
            var key = table.Columns.ToList().FindIndex(c => c.Name == table.PrimaryKey);
            IEnumerable<object?[]> rows = table.Key.Kind == ColumnKind.String
                ? source.Rows[table.Name].OrderBy(r => (string)r[key]!, StringComparer.Ordinal)
                : source.Rows[table.Name].OrderBy(r => Convert.ToInt64(r[key]));
            foreach (var row in rows) yield return (object?[])row.Clone();
        }

        public Task<long?> SequenceValueAsync(ImportTable table, CancellationToken cancellationToken) =>
            Task.FromResult<long?>(source.Sequences.TryGetValue(table.Name, out var value) ? value : null);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

public sealed class FakeSourceFactory(FakeSource source) : IImportSourceFactory
{
    public IImportSource Create(ImportSourceSettings settings, ImportPurpose purpose)
    {
        source.Purposes.Add(purpose);
        source.Settings = settings;
        return source;
    }
}

// The database part of the app (AddKlarixDatabase + DatabaseStartup) with the real importer on a fake PostgreSQL, the given
// settings and every log line captured. DB_* point at the fake unless the test overrides them.
public sealed class ImportHarness : IDisposable
{
    public const string Password = "pw-not-a-real-secret-41";

    private readonly ServiceProvider _services;

    public ImportHarness(string dataRoot, FakeSource source, IDictionary<string, string?>? settings = null, ImportHooks? hooks = null,
        TimeProvider? time = null)
        : this(dataRoot, new FakeSourceFactory(source), settings, hooks, time)
    {
    }

    /// <summary>With any source; PostgresSourceFactory for the tests against a real PostgreSQL server.</summary>
    public ImportHarness(string dataRoot, IImportSourceFactory sources, IDictionary<string, string?>? settings = null, ImportHooks? hooks = null,
        TimeProvider? time = null)
    {
        DataRoot = dataRoot;
        var all = new Dictionary<string, string?>
        {
            ["DB_HOST"] = FakeSource.Host,
            ["DB_NAME"] = FakeSource.Database,
            ["DB_USER"] = FakeSource.User,
            ["DB_PASSWORD"] = Password,
        };
        foreach (var (k, v) in settings ?? new Dictionary<string, string?>()) all[k] = v;
        Configuration = new ConfigurationBuilder().AddInMemoryCollection(all).Build();

        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(Log));
        services.AddSingleton<IConfiguration>(Configuration);
        services.AddSingleton(sources);
        if (hooks is not null) services.AddSingleton(hooks);
        if (time is not null) services.AddSingleton(time);
        services.AddKlarixDatabase(dataRoot, Configuration);
        _services = services.BuildServiceProvider();
    }

    public string DataRoot { get; }
    public IConfiguration Configuration { get; }
    public ListLoggerProvider Log { get; } = new();
    public IServiceProvider Services => _services;
    public DatabaseLocation Location => _services.GetRequiredService<DatabaseLocation>();
    public string File => Location.FilePath;
    public ImportComparisonState Status => _services.GetRequiredService<ImportComparisonState>();

    public Task<bool> StartAsync() => DatabaseStartup.RunAsync(_services, TestContext.Current.CancellationToken);

    public Task FirstStartCompletedAsync() => DatabaseStartup.MarkFirstStartCompletedAsync(_services, TestContext.Current.CancellationToken);

    public AppDbContext Context() => _services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext();

    public IReadOnlyList<string> Critical => Log.Lines(LogLevel.Critical);
    public IReadOnlyList<string> Warnings => Log.Lines(LogLevel.Warning);
    public IReadOnlyList<string> Info => Log.Lines(LogLevel.Information);
    public string AllText => string.Join("\n", Log.All);

    public ImportRecord? Record()
    {
        using var connection = new SqliteConnection(SqliteConnections.Maintenance(File, SqliteOpenMode.ReadWrite));
        connection.Open();
        return ImportRecord.ReadAsync(connection, TestContext.Current.CancellationToken).GetAwaiter().GetResult().Record;
    }

    public void Dispose()
    {
        _services.Dispose();
        SqliteConnections.ClearPool(Path.Combine(DataRoot, DatabaseLocation.FileName));
    }

    /// <summary>Starts once on the folder and asserts it worked.</summary>
    public static void StartOnce(string dataRoot, FakeSource source, IDictionary<string, string?>? settings = null)
    {
        using var harness = new ImportHarness(dataRoot, source, settings);
        Assert.True(harness.StartAsync().GetAwaiter().GetResult(), harness.AllText);
    }
}
