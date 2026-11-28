using System.Diagnostics;
using System.Runtime.InteropServices;
using Klarix.Api.Data;
using Klarix.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Controllers;

// Server and database status for the admin area. Admin-only on the server (it exposes instance-
// wide counts and infrastructure details). The database connection is read-only here: it comes
// from configuration/environment (DB_HOST, DB_PORT, ...) and is never written by the API —
// a former PUT endpoint that rewrote appsettings.json was removed because any signed-in user
// could point the backend at a foreign database with it.
[ApiController]
[Route("api/system")]
[Authorize(Policy = Policies.AdminOnly)]
public class SystemController(
    IDbContextFactory<AppDbContext> factory,
    IWebHostEnvironment env,
    Klarix.Api.Versioning.VersionService version) : ApiControllerBase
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
    // Reports the PostgreSQL connection the running backend actually uses (after the DB_HOST
    // override), never the password.
    [HttpGet("connection")]
    public async Task<IActionResult> GetConnection()
    {
        await using var db = await factory.CreateDbContextAsync();
        var cs = db.Database.GetConnectionString() ?? "";
        var p = new Npgsql.NpgsqlConnectionStringBuilder(cs);
        return Ok(new
        {
            provider = "postgres",
            host     = p.Host ?? "",
            port     = p.Port.ToString(),
            database = p.Database ?? "",
            username = p.Username ?? "",
            readOnly = true,
        });
    }

    // ── DB Monitoring ────────────────────────────────────────
    [HttpGet("db-stats")]
    public async Task<IActionResult> GetDbStats()
    {
        await using var db = await factory.CreateDbContextAsync();
        await db.Database.OpenConnectionAsync();
        await using var cmd = db.Database.GetDbConnection().CreateCommand();

        cmd.CommandText = @"
            SELECT
                pg_size_pretty(pg_database_size(current_database()))  AS db_size,
                pg_database_size(current_database())                   AS db_size_bytes,
                numbackends                                            AS active_connections,
                (SELECT setting::int FROM pg_settings WHERE name = 'max_connections') AS max_connections,
                xact_commit                                            AS commits,
                xact_rollback                                          AS rollbacks,
                CASE WHEN blks_hit + blks_read > 0
                     THEN round(blks_hit * 100.0 / (blks_hit + blks_read), 1)
                     ELSE 100 END                                      AS cache_hit_ratio,
                deadlocks,
                temp_files,
                pg_postmaster_start_time()                             AS started_at
            FROM pg_stat_database
            WHERE datname = current_database()";

        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return Ok(null);

        return Ok(new
        {
            dbSize            = reader["db_size"].ToString(),
            dbSizeBytes       = Convert.ToInt64(reader["db_size_bytes"]),
            activeConnections = Convert.ToInt32(reader["active_connections"]),
            maxConnections    = Convert.ToInt32(reader["max_connections"]),
            commits           = Convert.ToInt64(reader["commits"]),
            rollbacks         = Convert.ToInt64(reader["rollbacks"]),
            cacheHitRatio     = Convert.ToDouble(reader["cache_hit_ratio"]),
            deadlocks         = Convert.ToInt64(reader["deadlocks"]),
            tempFiles         = Convert.ToInt64(reader["temp_files"]),
            startedAt         = Convert.ToDateTime(reader["started_at"]),
        });
    }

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
