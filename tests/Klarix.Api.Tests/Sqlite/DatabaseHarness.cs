using Klarix.Api.Data;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Klarix.Api.Tests.Sqlite;

// The database part of the app (AddKlarixDatabase + DatabaseStartup) on its own, without the web app: one data folder, the
// given settings, an optional fake for the move from PostgreSQL, and every log line captured.
public sealed class DatabaseHarness : IDisposable
{
    private readonly ServiceProvider _services;

    public DatabaseHarness(string dataRoot, IDictionary<string, string?>? settings = null, IPostgresImporter? importer = null)
    {
        DataRoot = dataRoot;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings ?? new Dictionary<string, string?>()).Build();
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(Log));
        services.AddSingleton<IConfiguration>(configuration);
        if (importer is not null) services.AddSingleton(importer);
        services.AddKlarixDatabase(dataRoot, configuration);
        _services = services.BuildServiceProvider();
    }

    public string DataRoot { get; }
    public ListLoggerProvider Log { get; } = new();
    public IServiceProvider Services => _services;
    public DatabaseLocation Location => _services.GetRequiredService<DatabaseLocation>();

    public Task<bool> StartAsync() => DatabaseStartup.RunAsync(_services, TestContext.Current.CancellationToken);

    public AppDbContext Context() => _services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext();

    public IReadOnlyList<string> Critical => Log.Lines(LogLevel.Critical);

    public void Dispose()
    {
        _services.Dispose();   // releases the single-instance lock
        SqliteConnections.ClearPool(Path.Combine(DataRoot, DatabaseLocation.FileName));
    }

    // Runs one statement on a database file outside the app (pooled connections of the app are not involved).
    public static object? Sql(string file, string sql, params (string Name, object Value)[] parameters)
    {
        using var connection = new SqliteConnection(SqliteConnections.Maintenance(file));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return command.ExecuteScalar();
    }

    // A data folder with a fresh, migrated klarix.db (and its marker), made by the real start sequence.
    public static void Prepare(string dataRoot)
    {
        using var harness = new DatabaseHarness(dataRoot);
        Assert.True(harness.StartAsync().GetAwaiter().GetResult(), string.Join("\n", harness.Log.All));
    }
}

public sealed class ListLoggerProvider : ILoggerProvider
{
    private readonly List<(LogLevel Level, string Category, string Message)> _entries = [];

    public IReadOnlyList<string> All { get { lock (_entries) return _entries.Select(e => $"{e.Level} {e.Category}: {e.Message}").ToList(); } }

    public IReadOnlyList<string> Lines(LogLevel level)
    {
        lock (_entries) return _entries.Where(e => e.Level == level).Select(e => e.Message).ToList();
    }

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);
    public void Dispose() { }

    private sealed class Logger(ListLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (owner._entries) owner._entries.Add((logLevel, category, formatter(state, exception)));
        }
    }
}

// Records what DatabaseStartup asked of the move from PostgreSQL and answers as configured.
public sealed class FakeImporter : IPostgresImporter
{
    public List<string> Calls { get; } = [];
    public PostgresImportResult Answer { get; init; } = PostgresImportResult.Done;
    public Action? OnFinishPublish { get; init; }
    public Action? OnImport { get; init; }

    public Task<PostgresImportResult> FinishPublishAsync(CancellationToken cancellationToken) { Calls.Add("finish"); OnFinishPublish?.Invoke(); return Task.FromResult(Answer); }
    public Task<PostgresImportResult> ReimportAsync(string token, CancellationToken cancellationToken) { Calls.Add("reimport:" + token); return Task.FromResult(Answer); }
    public Task<PostgresImportResult> CompareAsync(CancellationToken cancellationToken) { Calls.Add("compare"); return Task.FromResult(Answer); }
    public Task<PostgresImportResult> ImportAsync(CancellationToken cancellationToken) { Calls.Add("import"); OnImport?.Invoke(); return Task.FromResult(Answer); }
    public Task AfterMigrationAsync(CancellationToken cancellationToken) { Calls.Add("after-migration"); return Task.CompletedTask; }
    public Task MarkFirstStartCompletedAsync(CancellationToken cancellationToken) { Calls.Add("first-start-completed"); return Task.CompletedTask; }
}
