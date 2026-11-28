using System.Security.Cryptography;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public enum RefreshFailure { None, Invalid, Expired, Reused, Conflict }

// SessionVersion: the session version the rotated session belongs to; the new access token must
// carry exactly this value (not a fresher one read later), see AuthController.Refresh.
public record RefreshResult(bool Success, RefreshFailure Failure, ApplicationUser? User, string? RawToken, int SessionVersion = 0);

public class RefreshTokenService(
    IDbContextFactory<AppDbContext> factory, ILogger<RefreshTokenService> logger, ActivityLogService activityLog,
    UserSecurityCache securityCache, StepUpService stepUp)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    // Two browser tabs share one cookie and may refresh at the same moment. The slower one then
    // presents a token that the faster one rotated a moment ago. Inside this grace window that is
    // treated as a harmless race (401 refresh_conflict, the tab retries with the new cookie)
    // instead of theft; outside it, reuse revokes the whole token family.
    private static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(30);

    private static string NewRawToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static string Hash(string raw) =>
        Convert.ToBase64String(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw)));

    public async Task<string> IssueAsync(int userId, string ip)
    {
        await using var db = await factory.CreateDbContextAsync();
        var raw = NewRawToken();
        // Read after the caller saved its own changes (a password change bumps the version first).
        var sessionVersion = await db.Users.Where(u => u.Id == userId).Select(u => u.SessionVersion).FirstAsync();
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId         = userId,
            TokenHash      = Hash(raw),
            ExpiresAt      = DateTime.UtcNow.Add(Lifetime),
            CreatedByIp    = Truncate(ip, 64),
            SessionVersion = sessionVersion,
        });
        await db.SaveChangesAsync();
        return raw;
    }

    // Validates the presented refresh token, revokes it and issues its successor (rotation).
    // The revoke is a conditional UPDATE ... WHERE RevokedAt IS NULL, so of two concurrent
    // requests with the same token exactly one wins; the other is treated like a reuse.
    public async Task<RefreshResult> RotateAsync(string rawToken, string ip)
    {
        if (rawToken.Length > FieldRules.TokenMaxLength)
            return new RefreshResult(false, RefreshFailure.Invalid, null, null);

        await using var db = await factory.CreateDbContextAsync();
        var hash = Hash(rawToken);
        var token = await db.RefreshTokens
            .AsNoTracking()
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == hash);

        if (token is null)
            return new RefreshResult(false, RefreshFailure.Invalid, null, null);

        if (token.RevokedAt is not null)
            return await HandleReuseAsync(db, token);

        if (token.ExpiresAt < DateTime.UtcNow)
            return new RefreshResult(false, RefreshFailure.Expired, null, null);

        // Issued before an "end all sessions" (password change/reset, role change, 2FA reset,
        // token reuse) that this token somehow survived: the session is over.
        if (token.SessionVersion != token.User.SessionVersion)
        {
            await db.RefreshTokens.Where(t => t.Id == token.Id && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow));
            return new RefreshResult(false, RefreshFailure.Invalid, null, null);
        }

        var newRaw  = NewRawToken();
        var newHash = Hash(newRaw);
        var now     = DateTime.UtcNow;
        var won = await db.RefreshTokens
            .Where(t => t.Id == token.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt, now)
                .SetProperty(t => t.ReplacedByTokenHash, newHash));
        if (won == 0)
            return new RefreshResult(false, RefreshFailure.Conflict, null, null);

        db.RefreshTokens.Add(new RefreshToken
        {
            UserId         = token.UserId,
            TokenHash      = newHash,
            ExpiresAt      = now.Add(Lifetime),
            CreatedByIp    = Truncate(ip, 64),
            SessionVersion = token.SessionVersion,
        });
        await db.SaveChangesAsync();

        // Race with "end all sessions": that path bumps SessionVersion first and revokes the
        // tokens afterwards. If the bump landed before this read, the successor is ended here; if
        // it lands after it, the revoke that follows the bump also catches the successor (it is
        // already inserted). Either way no successor outlives the reset.
        var currentVersion = await db.Users.Where(u => u.Id == token.UserId).Select(u => u.SessionVersion).FirstAsync();
        if (currentVersion != token.SessionVersion)
        {
            await db.RefreshTokens.Where(t => t.TokenHash == newHash && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow));
            return new RefreshResult(false, RefreshFailure.Invalid, null, null);
        }
        return new RefreshResult(true, RefreshFailure.None, token.User, newRaw, token.SessionVersion);
    }

    private async Task<RefreshResult> HandleReuseAsync(AppDbContext db, RefreshToken token)
    {
        // Revoked by logout, password change or an admin action, not by rotation: the session is
        // simply over, nothing was stolen.
        if (token.ReplacedByTokenHash is null)
            return new RefreshResult(false, RefreshFailure.Invalid, null, null);

        if (token.RevokedAt > DateTime.UtcNow - ReuseGrace)
        {
            // A parallel tab rotated it a moment ago: the client should retry with the new cookie.
            // Unless the successor has meanwhile been ended (logout, password change, admin
            // action): then retrying cannot help and the session is simply over.
            var successorEnded = await db.RefreshTokens.AnyAsync(t =>
                t.TokenHash == token.ReplacedByTokenHash && t.RevokedAt != null && t.ReplacedByTokenHash == null);
            return new RefreshResult(false, successorEnded ? RefreshFailure.Invalid : RefreshFailure.Conflict, null, null);
        }

        // A superseded token presented again long after rotation: whoever holds it is not the
        // legitimate client (that one already has the successor). End every session of the user.
        // The access tokens end as well (bumped session version), not only the refresh tokens.
        logger.LogWarning("Wiederverwendung eines widerrufenen Refresh-Tokens für User {UserId} — widerrufe alle Sitzungen.", token.UserId);
        await db.Users.Where(u => u.Id == token.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.SessionVersion, u => u.SessionVersion + 1));
        await RevokeAllForUserAsync(token.UserId, db);
        stepUp.RevokeAllFor(token.UserId);
        securityCache.Invalidate(token.UserId);
        await activityLog.LogAsync(token.UserId, token.User?.Username ?? "", LogActions.RefreshTokenReuse, LogCategories.Error,
            detail: "Verbrauchtes Sitzungs-Token erneut verwendet, alle Sitzungen beendet");
        return new RefreshResult(false, RefreshFailure.Reused, null, null);
    }

    // Logout: ends the session of this refresh token. Returns its owner when the token was still
    // active, null for an unknown, expired or already ended token (logout stays idempotent).
    public async Task<(int UserId, string Username)?> RevokeAsync(string rawToken)
    {
        if (rawToken.Length > FieldRules.TokenMaxLength) return null;
        await using var db = await factory.CreateDbContextAsync();
        var hash = Hash(rawToken);
        var owner = await db.RefreshTokens
            .Where(t => t.TokenHash == hash && t.RevokedAt == null)
            .Select(t => new { t.UserId, t.User.Username, t.ExpiresAt })
            .FirstOrDefaultAsync();
        var revoked = await db.RefreshTokens
            .Where(t => t.TokenHash == hash && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow));
        return owner is not null && revoked == 1 && owner.ExpiresAt > DateTime.UtcNow ? (owner.UserId, owner.Username) : null;
    }

    // Ends every session of a user (password change/reset, role change, 2FA reset, token theft).
    public async Task RevokeAllForUserAsync(int userId, AppDbContext? existing = null)
    {
        if (existing is not null)
        {
            await Revoke(existing);
            return;
        }
        await using var db = await factory.CreateDbContextAsync();
        await Revoke(db);

        Task<int> Revoke(AppDbContext ctx) => ctx.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow));
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
