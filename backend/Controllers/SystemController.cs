using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Data.Postgres;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Desktop;
using Klarix.Api.Dtos;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Controllers;

// Server and database status for the admin area. Admin-only on the server (it exposes instance-
// wide counts and infrastructure details). The database is the SQLite file of the data folder:
// where it lives follows from DATA_PATH and is never written by the API (a former PUT endpoint
// that rewrote the connection was removed because any signed-in user could point the backend at
// a foreign database with it). The backups of that file are listed and made here.
[ApiController]
[Route("api/system")]
[Authorize(Policy = Policies.AdminOnly)]
public class SystemController(
    IDbContextFactory<AppDbContext> factory,
    IWebHostEnvironment env,
    Klarix.Api.Versioning.VersionService version,
    DatabaseLocation location,
    DatabaseBackupService backups,
    WalCheckpointService checkpoint,
    StorageLocationCheck storageCheck,
    ImportComparisonState comparison,
    ActivityLogService log) : ApiControllerBase
{
    // ── Info ─────────────────────────────────────────────────
    [HttpGet("info")]
    public async Task<IActionResult> GetInfo()
    {
        await using var db = await factory.CreateDbContextAsync();

        var stats = new
        {
            users        = await db.Users.CountAsync(),
            transactions = await db.Transactions.CountAsync(),
            accounts     = await db.Accounts.CountAsync(),
            categories   = await db.Categories.CountAsync(),
            budgets      = await db.Budgets.CountAsync(),
            goals        = await db.Goals.CountAsync(),
            debts        = await db.Debts.CountAsync(),
        };

        return Ok(new { stats });
    }

    // ── Connection (read-only) ───────────────────────────────
    // The database is the SQLite file of the data folder; its place follows from DATA_PATH and is never written by the API.
    // Server only: the Windows program shows its data folder in the program settings (GET /api/desktop) instead.
    [HttpGet("connection")]
    [ServerOnly]
    public IActionResult GetConnection() =>
        Ok(new ConnectionDto("sqlite", location.FilePath, ReadOnly: true));

    // ── DB Monitoring ────────────────────────────────────────
    [HttpGet("db-stats")]
    public async Task<IActionResult> GetDbStats(CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        // Opened through EF so the per-connection pragmas of the app (synchronous, busy_timeout) are applied before they are read.
        await db.Database.OpenConnectionAsync(cancellationToken);
        var connection = db.Database.GetDbConnection();

        // The settings are read on a connection of the app itself, so "synchronous" shows what the app really runs with.
        var sqliteVersion = await ScalarAsync(connection, "SELECT sqlite_version();", cancellationToken);
        var journalMode = await ScalarAsync(connection, "PRAGMA journal_mode;", cancellationToken);
        var synchronous = await ScalarAsync(connection, "PRAGMA synchronous;", cancellationToken);
        var pageSize = await ScalarAsync(connection, "PRAGMA page_size;", cancellationToken);
        var freePages = await ScalarAsync(connection, "PRAGMA freelist_count;", cancellationToken);

        var language = Language;
        var backupList = backups.List();
        var failure = backups.LastError;

        return Ok(new DbStatsDto(
            Provider: "sqlite",
            SqliteVersion: Convert.ToString(sqliteVersion, CultureInfo.InvariantCulture) ?? "",
            File: location.FilePath,
            DbSizeBytes: SizeOf(location.FilePath),
            WalSizeBytes: SizeOf(location.WalPath),
            JournalMode: (Convert.ToString(journalMode, CultureInfo.InvariantCulture) ?? "").ToLowerInvariant(),
            Synchronous: SynchronousName(Convert.ToInt64(synchronous, CultureInfo.InvariantCulture)),
            PageSizeBytes: Convert.ToInt32(pageSize, CultureInfo.InvariantCulture),
            FreePages: Convert.ToInt64(freePages, CultureInfo.InvariantCulture),
            LastCheckpointAt: checkpoint.LastCheckpointAt?.UtcDateTime,
            StorageWarning: storageCheck.FileSystemType,
            Backups: new BackupStatsDto(
                backups.Folder,
                backupList.Count,
                backupList.Count > 0 ? ToDto(backupList[0]) : null,
                failure is null ? null : new BackupErrorDto(failure.Code, failure.Message.In(language), failure.At)),
            Import: await ReadImportAsync(db, cancellationToken)));
    }

    private static async Task<object?> ScalarAsync(System.Data.Common.DbConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync(cancellationToken);
    }

    private static long SizeOf(string path)
    {
        try { return System.IO.File.Exists(path) ? new FileInfo(path).Length : 0; }
        catch (IOException) { return 0; }
    }

    // PRAGMA synchronous answers a number; the page shows the name.
    private static string SynchronousName(long value) => value switch
    {
        0 => "off",
        1 => "normal",
        2 => "full",
        3 => "extra",
        _ => value.ToString(CultureInfo.InvariantCulture),
    };

    // The record of the move from PostgreSQL (SystemSettings "database.import"), and what the comparison with PostgreSQL at this
    // start found. Missing or unreadable record: no import part.
    private async Task<ImportStatsDto?> ReadImportAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var row = await db.SystemSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == ImportRecord.Key, cancellationToken);
        if (ImportRecord.Parse(row?.Value) is not { } record) return null;
        return new ImportStatsDto(DateTime.SpecifyKind(record.ImportedAt, DateTimeKind.Utc), record.Source.Display,
            record.Tables.Count, record.TotalRows, comparison.PostgresUnchanged);
    }

    // ── Backups ──────────────────────────────────────────────
    // Admin only, like the whole controller. No step-up: a backup shows nobody any data. Restoring is not offered here on
    // purpose (it would have to replace the running database); that is the command "restore" of the app.
    [HttpGet("backups")]
    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    public IActionResult GetBackups() =>
        Ok(new BackupListDto(backups.Folder, backups.List().Select(ToDto).ToList()));

    [HttpPost("backups")]
    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    public async Task<IActionResult> CreateBackup(CancellationToken cancellationToken)
    {
        BackupInfo backup;
        try
        {
            backup = await backups.CreateAsync("manual", cancellationToken);
        }
        catch (BackupException ex)
        {
            return new ApiErrorResult(BackupErrors.Status(ex.Code), ex.Code, ex.UserMessage, ex, errorId: BackupErrors.ErrorIdOf(ex));
        }

        await log.LogAsync(UserSecurityCache.UserIdOf(User), User.FindFirst("name")?.Value ?? "", LogActions.BackupCreated,
            LogCategories.Admin, detail: $"{backup.FileName}, {BackupFiles.Megabytes(backup.SizeBytes)} MB");
        return StatusCode(StatusCodes.Status201Created, ToDto(backup));
    }

    private static BackupItemDto ToDto(BackupInfo backup) => new(backup.FileName, backup.Kind.Name(), backup.CreatedAt, backup.SizeBytes);

    // ── Server Stats ─────────────────────────────────────────
    [HttpGet("server-stats")]
    public async Task<IActionResult> GetServerStats()
    {
        double cpuPct;
        long memTotal, memAvailable;

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            static long[] ReadCpuTimes()
            {
                var line = System.IO.File.ReadLines("/proc/stat").First();
                return line.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                           .Skip(1).Take(7).Select(long.Parse).ToArray();
            }
            var snap1 = ReadCpuTimes();
            await Task.Delay(400);
            var snap2     = ReadCpuTimes();
            var idleDiff  = snap2[3] - snap1[3];
            var totalDiff = snap2.Zip(snap1, (a, b) => a - b).Sum();
            cpuPct = totalDiff > 0 ? Math.Round((1.0 - (double)idleDiff / totalDiff) * 100, 1) : 0;

            memTotal = memAvailable = 0;
            foreach (var l in await System.IO.File.ReadAllLinesAsync("/proc/meminfo"))
            {
                var p = l.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if      (p[0] == "MemTotal:")     memTotal     = long.Parse(p[1]) * 1024;
                else if (p[0] == "MemAvailable:") memAvailable = long.Parse(p[1]) * 1024;
            }
        }
        else
        {
            var proc = Process.GetCurrentProcess();
            var cpu1 = proc.TotalProcessorTime;
            var w1   = DateTime.UtcNow;
            await Task.Delay(400);
            proc.Refresh();
            cpuPct = Math.Round(
                (proc.TotalProcessorTime - cpu1).TotalMilliseconds /
                ((DateTime.UtcNow - w1).TotalMilliseconds * Environment.ProcessorCount) * 100, 1);
            var gc   = GC.GetGCMemoryInfo();
            memTotal     = gc.TotalAvailableMemoryBytes;
            memAvailable = memTotal - Environment.WorkingSet;
        }

        var appRoot   = env.ContentRootPath;
        // On Linux: deduplicate btrfs subvolumes — one entry per block device (shortest mount point wins)
        HashSet<string>? realMounts = null;
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && System.IO.File.Exists("/proc/mounts"))
        {
            var deviceToMount = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var line in System.IO.File.ReadAllLines("/proc/mounts"))
            {
                var parts = line.Split(' ', 3);
                if (parts.Length < 2 || !parts[0].StartsWith("/dev/")) continue;
                var device = parts[0];
                var mount  = parts[1].TrimEnd('/') is "" ? "/" : parts[1].TrimEnd('/');
                // Keep the shortest (most root-like) mount point per device
                if (!deviceToMount.TryGetValue(device, out var existing) || mount.Length < existing.Length)
                    deviceToMount[device] = mount;
            }
            realMounts = new HashSet<string>(deviceToMount.Values, StringComparer.Ordinal);
        }

        var allDrives = DriveInfo.GetDrives()
            .Where(d => d.IsReady && (
                realMounts != null
                    ? realMounts.Contains(d.RootDirectory.FullName.TrimEnd('/') is "" ? "/" : d.RootDirectory.FullName.TrimEnd('/'))
                    : d.DriveType == DriveType.Fixed))
            .ToArray();

        // App drive = drive whose root is the longest prefix of appRoot
        var appDrive = allDrives
            .Where(d => appRoot.StartsWith(d.RootDirectory.FullName, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(d => d.RootDirectory.FullName.Length)
            .FirstOrDefault();

        var drives = allDrives
            .Select(d =>
            {
                try
                {
                    var n = d.Name.TrimEnd('\\', '/');
                    return new
                    {
                        name       = n.Length > 0 ? n : "/",
                        totalBytes = d.TotalSize,
                        usedBytes  = d.TotalSize - d.AvailableFreeSpace,
                        isAppDrive = d == appDrive,
                    };
                }
                catch { return null; }
            })
            .Where(d => d != null)
            .OrderByDescending(d => d!.isAppDrive)
            .ThenBy(d => d!.name)
            .ToArray();

        return Ok(new
        {
            cpu           = cpuPct,
            memUsedBytes  = memTotal - memAvailable,
            memTotalBytes = memTotal,
            drives,
            hostname      = Environment.MachineName,
            os = RuntimeInformation.OSDescription,
            dotnetVersion = Environment.Version.ToString(),
            appVersion = version.Display,
            cpuCores = Environment.ProcessorCount,

        });
    }
}
