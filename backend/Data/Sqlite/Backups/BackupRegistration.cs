using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Klarix.Api.Data.Sqlite.Backups;

// The app's own backups: the in-process service (also what the Windows program calls through
// IDatabaseBackup), the schedule, and the command "restore". The verified copy itself is SqliteBackup.
public static class BackupRegistration
{
    public static IServiceCollection AddDatabaseBackups(this IServiceCollection services)
    {
        services.TryAddSingleton(sp => BackupOptions.From(sp.GetRequiredService<IConfiguration>()));
        services.TryAddSingleton<ImportComparisonState>();
        services.AddSingleton<DatabaseBackupService>();
        services.AddSingleton<IDatabaseBackup>(sp => sp.GetRequiredService<DatabaseBackupService>());
        // Registered after the checkpoint service (AddKlarixDatabase), so it is stopped before it.
        services.AddHostedService<BackupSchedulerService>();
        return services;
    }

    /// <summary>The command "restore &lt;file&gt;". Exit codes: 0 restored, 1 refused or failed.</summary>
    public static Task<int> RunRestoreCommandAsync(string[] args, DatabaseLocation location, IConfiguration configuration) =>
        RestoreCommand.RunAsync(args, location, Console.Out, Console.Error);
}
