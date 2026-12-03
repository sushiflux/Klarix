using Microsoft.Data.Sqlite;

namespace Klarix.Api.Data.Sqlite;

// Keeps the write-ahead log (klarix.db-wal) small. SQLite checkpoints on its own, but only when no reader is in the way; under
// steady reads the measurement saw the log grow to 1 GB. Every 10 minutes, once after the start migrations and when the app
// stops, a TRUNCATE checkpoint on a connection of its own writes the log back into the database and empties it
// (journal_size_limit caps what is left after a checkpoint). If it cannot finish because the database is read all the time
// and the log is already large, a warning goes to the log, at most once per hour.
public sealed class WalCheckpointService(DatabaseLocation location, TimeProvider time, ILogger<WalCheckpointService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);
    public const long WarnAboveBytes = 256L * 1024 * 1024;
    private static readonly TimeSpan WarnAtMostEvery = TimeSpan.FromHours(1);

    private readonly Lock _gate = new();
    private DateTimeOffset? _lastWarning;
    private DateTimeOffset? _lastCheckpointAt;

    /// <summary>Time of the last checkpoint that finished completely (busy = 0); null until the first one (admin page).</summary>
    public DateTimeOffset? LastCheckpointAt
    {
        get { lock (_gate) return _lastCheckpointAt; }
    }

    public sealed record Result(bool Busy, long LogFrames, long CheckpointedFrames);

    /// <summary>Runs one TRUNCATE checkpoint now. Null when the database file does not exist (yet).</summary>
    public async Task<Result?> CheckpointAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(location.FilePath)) return null;
        await using var connection = await SqliteConnections.OpenMaintenanceAsync(location.FilePath, SqliteOpenMode.ReadWrite, cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;
        var result = new Result(reader.GetInt64(0) != 0, reader.GetInt64(1), reader.GetInt64(2));

        if (!result.Busy)
        {
            lock (_gate) _lastCheckpointAt = time.GetUtcNow();
        }
        else
        {
            WarnIfLarge();
        }
        return result;
    }

    private void WarnIfLarge()
    {
        long size;
        try { size = File.Exists(location.WalPath) ? new FileInfo(location.WalPath).Length : 0; }
        catch (IOException) { return; }
        if (size <= WarnAboveBytes) return;

        var now = time.GetUtcNow();
        lock (_gate)
        {
            if (_lastWarning is { } last && now - last < WarnAtMostEvery) return;
            _lastWarning = now;
        }
        logger.LogWarning(
            "Das Schreibprotokoll klarix.db-wal ist {Megabytes} MB groß und konnte nicht zurückgesetzt werden, weil die Datenbank ständig gelesen wird. Klarix versucht es in 10 Minuten erneut.",
            size / (1024 * 1024));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(Interval, time, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            await RunSafelyAsync(stoppingToken);
        }
    }

    // Registered before the other hosted services, so it is stopped after them (reverse order): the last checkpoint sees the
    // final writes. Then the pooled connections of the file are closed, which lets SQLite remove -wal and -shm.
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await RunSafelyAsync(CancellationToken.None);
        SqliteConnections.ClearPool(location.FilePath);
    }

    private async Task RunSafelyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await CheckpointAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // stopping
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Checkpoint des Schreibprotokolls klarix.db-wal fehlgeschlagen: {Cause}. Klarix versucht es in 10 Minuten erneut.", ex.Message);
        }
    }
}
