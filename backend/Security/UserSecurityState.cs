using System.Security.Claims;
using Klarix.Api.Data;
using Klarix.Api.Localization;
using Klarix.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Klarix.Api.Security;

public sealed record UserSecurityInfo(int UserId, string Role, int SessionVersion, bool MustChangePassword, bool MustSetup2FA);

// The access token carries role and session version as claims, but the database decides. Every
// authenticated request compares the token against this (briefly cached) state, so a password
// change, admin reset, role change or deleted account takes effect on the next request instead of
// after the token's 15-minute lifetime. Writes call Invalidate so the cache never serves a stale
// "still admin" answer within this process.
public sealed class UserSecurityCache(IDbContextFactory<AppDbContext> factory, IMemoryCache cache, Klarix.Api.Hosting.EditionContext? edition = null)
{
    public const string SessionVersionClaim = "sv";
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);
    private long _generation;
    // Per-user generation, bumped by Invalidate. It is part of the cache key and the key is taken
    // BEFORE the database read: a read that started before a write (and so may carry the old
    // role or session version) stores its result under the old key, which nobody asks for after
    // Invalidate. Without it such a read could refill the cache right after Invalidate and keep
    // the stale state alive for the whole TTL.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, long> _userGenerations = new();

    private string Key(int userId) =>
        $"usersec:{Interlocked.Read(ref _generation)}:{_userGenerations.GetValueOrDefault(userId)}:{userId}";

    public async Task<UserSecurityInfo?> GetAsync(int userId, bool fresh = false)
    {
        var key = Key(userId);
        if (!fresh && cache.TryGetValue(key, out UserSecurityInfo? cached)) return cached;

        await using var db = await factory.CreateDbContextAsync();
        var u = await db.Users
            .Where(x => x.Id == userId)
            .Select(x => new
            {
                x.Id, x.Role, x.SessionVersion, x.MustChangePassword, x.TwoFactorEnabled,
                HasWebAuthn = db.WebAuthnCredentials.Any(c => c.UserId == x.Id),
            })
            .FirstOrDefaultAsync();

        UserSecurityInfo? info = null;
        if (u is not null)
        {
            var require2Fa = await db.SystemSettings
                .Where(s => s.Key == AppSettingsService.Keys.SecurityRequire2FA)
                .Select(s => s.Value)
                .FirstOrDefaultAsync() == "true";
            // A stored passkey satisfies "2FA required" only where passkeys can be used (not in the Windows program).
            var hasUsablePasskey = u.HasWebAuthn && (edition ?? Klarix.Api.Hosting.EditionContext.Server).PasskeysAvailable;
            info = new UserSecurityInfo(u.Id, u.Role, u.SessionVersion, u.MustChangePassword,
                require2Fa && !u.TwoFactorEnabled && !hasUsablePasskey);
        }

        cache.Set(key, info, Ttl);
        return info;
    }

    public void Invalidate(int userId)
    {
        var old = Key(userId);
        _userGenerations.AddOrUpdate(userId, 1, (_, g) => g + 1);
        cache.Remove(old);
    }

    // Instance-wide settings (e.g. "2FA required") change everyone's state at once.
    public void InvalidateAll() => Interlocked.Increment(ref _generation);

    public static int? UserIdOf(ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}

// Server-side enforcement of "must change password" and "must set up 2FA". The frontend redirect
// alone is not a barrier: anyone holding the token could call the API directly. While a flag is
// set, only the endpoints needed to resolve it (plus session basics) are reachable.
public static class SessionEnforcement
{
    public const string InfoItemKey = "klarix.usersec";

    private static readonly string[] AlwaysAllowedPrefixes =
    [
        "/api/auth/",           // me, logout, refresh, step-up, rules
        "/api/profile/password",
        "/api/profile/2fa",
        "/api/profile/webauthn",
        "/api/app-settings/public",
        "/api/version",
        "/api/health",
    ];

    public static IApplicationBuilder UseSessionEnforcement(this IApplicationBuilder app) =>
        app.Use(async (ctx, next) =>
        {
            if (ctx.Items[InfoItemKey] is UserSecurityInfo info &&
                (info.MustChangePassword || info.MustSetup2FA) &&
                !IsAllowed(ctx.Request))
            {
                if (info.MustChangePassword)
                    await ApiError.WriteAsync(ctx, StatusCodes.Status403Forbidden, ErrorCodes.PasswordChangeRequired,
                        Messages.Auth.PasswordChangeRequired);
                else
                    await ApiError.WriteAsync(ctx, StatusCodes.Status403Forbidden, ErrorCodes.TwoFactorSetupRequired,
                        Messages.Auth.TwoFactorSetupRequired);
                return;
            }
            await next();
        });

    private static bool IsAllowed(HttpRequest req)
    {
        var path = req.Path.Value ?? "";
        if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)) return true;
        // Reading the own profile is needed to render the forced-change screen.
        if (HttpMethods.IsGet(req.Method) && path.Equals("/api/profile", StringComparison.OrdinalIgnoreCase)) return true;
        foreach (var p in AlwaysAllowedPrefixes)
            if (path.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
