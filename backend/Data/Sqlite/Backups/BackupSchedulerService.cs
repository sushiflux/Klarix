namespace Klarix.Api.Data.Sqlite.Backups;

// The schedule of the automatic backups: the first one two minutes after the start, then every
// BACKUP_INTERVAL_HOURS (6). Registered after the checkpoint service, so it stops before it. The keep rules run once at the
// start too, which also covers the backups the start itself made before a migration (that folder is only trimmed here).
public sealed class BackupSchedulerService(DatabaseBackupService backups, TimeProvider time, ILogger<BackupSchedulerService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            backups.ApplyRetention();
            await Task.Delay(BackupOptions.FirstBackupDelay, time, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                await backups.RunAutomaticAsync(stoppingToken);
                await Task.Delay(backups.Options.Interval, time, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // stopping
        }
        catch (Exception ex)
        {
            // RunAutomaticAsync reports its own failures; reaching this means a bug. Say so instead of dying silently.
            log.LogError(ex, "Der Zeitplan der automatischen Sicherungen ist beendet: {Cause}. Klarix muss neu gestartet werden, damit er wieder läuft.", ex.Message);
        }
    }
}
