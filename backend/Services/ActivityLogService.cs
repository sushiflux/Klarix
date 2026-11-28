using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public record ActivityLogEntry(
    int      Id,
    int?     UserId,
    string   Username,
    string   Action,
    string   Category,
    DateTime OccurredAt,
    int?     TargetUserId,
    string?  TargetName,
    string?  Detail,
    string?  IpAddress
);

// Append-only audit trail (who did what, when, to whom, from where). Rows are only ever added;
// AppDbContext rejects updates and deletes of the table.
public class ActivityLogService(
    IDbContextFactory<AppDbContext> factory,
    IHttpContextAccessor http,
    ILogger<ActivityLogService> logger)
{
    public async Task LogAsync(
        int? userId, string username, string action, string category,
        int? targetUserId = null, string? targetName = null, string? detail = null)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            db.ActivityLogs.Add(new ActivityLog
            {
                UserId       = userId,
                // The name of a failed login comes from an anonymous caller: bounded and free of
                // control characters so it cannot forge lines in a log export.
                Username     = Clean(username, ActivityLog.MaxName) ?? "",
                Action       = action,
                Category     = category,
                OccurredAt   = DateTime.UtcNow,
                TargetUserId = targetUserId,
                TargetName   = Clean(targetName, ActivityLog.MaxName),
                Detail       = Clean(detail, ActivityLog.MaxDetail),
                IpAddress    = http.HttpContext is { } ctx ? Clean(ClientIp.Address(ctx), ActivityLog.MaxIp) : null,
            });
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            // A failed audit write must never break the action itself, but it must not vanish
            // either: it is the one place that shows a security event went unrecorded.
            logger.LogError(ex, "Aktivitätslog konnte nicht geschrieben werden (Aktion {Action}, Benutzer {User}).", action, username);
        }
    }

    private static string? Clean(string? value, int max)
    {
        if (value is null) return null;
        var chars = value.Select(c => char.IsControl(c) ? ' ' : c).ToArray();
        var text = new string(chars).Trim();
        return text.Length <= max ? text : text[..max];
    }

    public async Task<(List<ActivityLogEntry> Items, int Total)> GetPagedAsync(
        int page, int pageSize, string? category, string? action, int? userId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.ActivityLogs.AsQueryable();
        if (!string.IsNullOrEmpty(category)) q = q.Where(l => l.Category == category);
        if (!string.IsNullOrEmpty(action))   q = q.Where(l => l.Action   == action);
        // Entries the user did and entries that concern the user.
        if (userId is { } uid) q = q.Where(l => l.UserId == uid || l.TargetUserId == uid);

        var total = await q.CountAsync();
        var items = await q
            .OrderByDescending(l => l.OccurredAt)
            .ThenByDescending(l => l.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(l => new ActivityLogEntry(l.Id, l.UserId, l.Username, l.Action, l.Category, l.OccurredAt,
                l.TargetUserId, l.TargetName, l.Detail, l.IpAddress))
            .ToListAsync();

        return (items, total);
    }

    public async Task<List<string>> GetActionsAsync(string? category)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.ActivityLogs.AsQueryable();
        if (!string.IsNullOrEmpty(category)) q = q.Where(l => l.Category == category);
        return await q.Select(l => l.Action).Distinct().OrderBy(a => a).ToListAsync();
    }
}
