using Klarix.Api.Data.Sqlite.Backups;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Klarix.Api.Data.Sqlite;

public static class DatabaseRegistration
{
    /// <summary>
    /// Registers the SQLite database of the data folder: location, single-instance lock, contexts (every service keeps
    /// injecting IDbContextFactory&lt;AppDbContext&gt;), the checkpoint service, the start sequence (DatabaseStartup), the move
    /// from PostgreSQL and the backups. Call once; then await DatabaseStartup.RunAsync after building the app.
    /// </summary>
    public static IServiceCollection AddKlarixDatabase(this IServiceCollection services, string dataRoot, IConfiguration configuration)
    {
        var location = DatabaseLocation.FromConfiguration(dataRoot, configuration);
        services.AddSingleton(location);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<SingleInstanceLock>();
        services.AddSingleton<StorageLocationCheck>();
        services.AddSingleton<SqlitePragmaInterceptor>();

        services.AddDbContextFactory<SqliteAppDbContext>((sp, options) => options
            .UseSqlite(SqliteConnections.Runtime(location.FilePath), SqliteConnections.ConfigureProvider)
            .AddInterceptors(sp.GetRequiredService<SqlitePragmaInterceptor>()));
        services.AddSingleton<IDbContextFactory<AppDbContext>, DelegatingDbContextFactory<SqliteAppDbContext>>();

        // Registered here, before the app's other hosted services, so it is stopped after them (final checkpoint).
        services.AddSingleton<WalCheckpointService>();
        services.AddHostedService(sp => sp.GetRequiredService<WalCheckpointService>());

        services.AddSingleton<DatabaseStartup>();
        services.AddPostgresImport();
        services.AddDatabaseBackups();
        return services;
    }
}
