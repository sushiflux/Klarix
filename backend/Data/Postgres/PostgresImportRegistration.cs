using Klarix.Api.Data.Postgres;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Versioning;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Console;

namespace Klarix.Api.Data;

// The one-time move from PostgreSQL: the importer DatabaseStartup uses, and the command "import".
// Everything of it lives in Data/Postgres, so removing the move later is deleting that folder.
public static class PostgresImportRegistration
{
    public const string ProbeOption = "--probe";

    // Exit codes of the command "import".
    public const int ExitDone = 0;
    public const int ExitFailed = 1;
    public const int ExitProbePending = 2;
    public const int ExitDatabaseExists = 3;

    /// <summary>Registers the move. TryAdd throughout: a test can put a fake source, hooks or importer in first.</summary>
    public static IServiceCollection AddPostgresImport(this IServiceCollection services)
    {
        services.TryAddSingleton<IImportSourceFactory, PostgresSourceFactory>();
        // The result of the comparison with PostgreSQL, shown on the system page (db-stats import.postgresUnchanged).
        services.TryAddSingleton<ImportComparisonState>();
        services.TryAddSingleton<PostgresImporter>();
        services.TryAddSingleton<IPostgresImporter>(sp => sp.GetRequiredService<PostgresImporter>());
        return services;
    }

    /// <summary>The command "import" (and "import --probe"). Exit codes: 0 done, 1 failed, 2 probe stopped, 3 klarix.db exists.</summary>
    public static Task<int> RunImportCommandAsync(string[] args, DatabaseLocation location, IConfiguration configuration) =>
        RunImportCommandAsync(args, location, configuration, configureServices: null);

    /// <summary>As above; configureServices runs before the database services are added (tests put fakes and loggers in).</summary>
    public static async Task<int> RunImportCommandAsync(string[] args, DatabaseLocation location, IConfiguration configuration,
        Action<IServiceCollection>? configureServices, CancellationToken cancellationToken = default)
    {
        var probe = args is [ProbeOption];
        if (args.Length > 0 && !probe)
        {
            Console.Error.WriteLine($"[Klarix] Unbekannte Angabe für import: {string.Join(' ', args)}. Möglich sind \"import\" und \"import {ProbeOption}\".");
            return ExitFailed;
        }

        var services = new ServiceCollection();
        services.AddLogging(logging =>
        {
            logging.AddConsole(o => o.FormatterName = "klarix");
            logging.AddConsoleFormatter<KlarixLogFormatter, ConsoleFormatterOptions>(o => o.TimestampFormat = "HH:mm:ss ");
            // The command prints the lines of the move, not EF Core's or Npgsql's chatter.
            logging.AddFilter("Microsoft", LogLevel.Warning);
            logging.AddFilter("Npgsql", LogLevel.Warning);
            logging.AddFilter(StartupLogGate.ConnectionCategory, StartupLogGate.Allow);
        });
        services.AddSingleton(configuration);
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment
        {
            EnvironmentName = configuration["ASPNETCORE_ENVIRONMENT"] is { Length: > 0 } environment ? environment : Environments.Production,
            ApplicationName = "Klarix.Api",
            ContentRootPath = AppContext.BaseDirectory,
        });
        services.AddSingleton<VersionService>();
        configureServices?.Invoke(services);
        services.AddKlarixDatabase(location.DataRoot, configuration);

        await using var provider = services.BuildServiceProvider();
        var log = provider.GetRequiredService<ILoggerFactory>().CreateLogger(DatabaseStartup.LoggerCategory);
        var importer = provider.GetRequiredService<PostgresImporter>();
        var instanceLock = provider.GetRequiredService<SingleInstanceLock>();
        var where = provider.GetRequiredService<DatabaseLocation>();

        Directory.CreateDirectory(where.DataRoot);
        if (!instanceLock.TryAcquire())
        {
            log.LogCritical("Abgebrochen: Ein anderer Klarix-Prozess nutzt den Datenordner {DataRoot} bereits (Sperrdatei klarix.lock). Je Datenordner darf nur eine Klarix-Instanz laufen.",
                where.DataRoot);
            return ExitFailed;
        }

        if (string.IsNullOrWhiteSpace(configuration["DB_HOST"]))
        {
            log.LogCritical("Abgebrochen: DB_HOST ist nicht gesetzt. Der Befehl import braucht die bisherigen PostgreSQL-Angaben (DB_HOST, DB_PORT, DB_NAME, DB_USER, DB_PASSWORD).");
            return ExitFailed;
        }

        if (probe) return await importer.ProbeAsync(cancellationToken);

        // The same rows as the start (R1, R2, R8, R9), without starting the app.
        var leftovers = SecureFiles.DeleteExisting(where.ImportTempPath, where.ImportTempPath + "-journal");
        if (leftovers.Count > 0)
            log.LogInformation("Reste einer abgebrochenen Übernahme entfernt: {Files}.", string.Join(", ", leftovers));

        if (File.Exists(where.ImportReadyPath))
            return await importer.FinishPublishAsync(cancellationToken) == PostgresImportResult.Done ? ExitDone : ExitFailed;

        if (File.Exists(where.FilePath))
        {
            log.LogInformation("Es gibt schon eine klarix.db in {DataRoot}; nichts zu tun.", where.DataRoot);
            return ExitDatabaseExists;
        }

        if (File.Exists(where.MarkerPath))
        {
            log.LogCritical("Abgebrochen: Die Datenbankdatei {File} fehlt, obwohl in diesem Datenordner schon eine Klarix-Datenbank war ({Marker}). " +
                            "Eine Sicherung zurückspielen oder, für einen bewussten Neuanfang, die Datei klarix-database.json löschen.",
                where.FilePath, where.MarkerPath);
            return ExitFailed;
        }

        return await importer.ImportForCommandAsync(cancellationToken) == PostgresImportResult.Failed ? ExitFailed : ExitDone;
    }
}
