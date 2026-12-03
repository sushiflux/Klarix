using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Klarix.Api.Localization;
using Klarix.Api.Security;

namespace Klarix.Api.Desktop;

// Decides which caller may talk to the in-process server of the Windows program; it takes the place of the Host allowlist
// there (security headers and the CSRF header rule of RequestHardening stay). Sign-in comes on top: the guard decides which
// window may talk to the server, the sign-in decides who uses it.
//
//   every request : the connection comes from a loopback address (the server listens on 127.0.0.1 only; defence in depth)
//   /api/health   : exact Host                -> next, else 403 desktop.access_denied
//   /api/**       : exact Host AND the cookie -> next, else 403 desktop.access_denied
//   anything else : exact Host                -> next (static files, SPA fallback), else 400 host_not_allowed
//
// Exact Host ("127.0.0.1:<port>", ordinal) stops DNS rebinding. The cookie is a per-run secret the program sets in its own
// WebView before the first navigation (HttpOnly, SameSite=Strict, session only): other local programs and other Windows
// accounts do not have it, and a foreign web page in the user's browser can neither read it nor have it sent (other
// origin). A local process without the cookie never reaches the sign-in endpoint, so it cannot guess passwords.
public sealed class DesktopGuard
{
    public const string CookieName = "klarix_desktop";
    public const int TokenLength = 64;

    private static readonly TimeSpan LogInterval = TimeSpan.FromMinutes(10);
    private const int MaxRememberedHosts = 200;

    private readonly HashSet<string> _hosts;
    private readonly byte[] _token;
    private readonly string _expectedHost;
    private readonly ILogger _logger;
    private readonly TimeProvider _time;
    private readonly ConcurrentDictionary<string, DateTimeOffset> _loggedHosts = new(StringComparer.Ordinal);
    private long _lastCookieLogTicks = long.MinValue;

    public DesktopGuard(int port, int? devFrontendPort, string accessToken, ILogger logger, TimeProvider? time = null)
    {
        if (!IsWellFormedToken(accessToken))
            throw new ArgumentException($"The access token must be {TokenLength} lower-case hex characters.", nameof(accessToken));
        _token = Encoding.ASCII.GetBytes(accessToken);
        _expectedHost = HostOf(port);
        _hosts = new HashSet<string>(StringComparer.Ordinal) { _expectedHost };
        if (devFrontendPort is { } dev) _hosts.Add(HostOf(dev));
        _logger = logger;
        _time = time ?? TimeProvider.System;
    }

    public static string HostOf(int port) => $"127.0.0.1:{port.ToString(System.Globalization.CultureInfo.InvariantCulture)}";

    // Exactly 64 characters 0-9 / a-f. Checked for the configured token and for every cookie before comparing.
    public static bool IsWellFormedToken(string? value)
    {
        if (value is null || value.Length != TokenLength) return false;
        foreach (var c in value)
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f'))) return false;
        return true;
    }

    // True: the request may go on. False: the answer has been written.
    public async Task<bool> AdmitAsync(HttpContext ctx)
    {
        var path = ctx.Request.Path;
        var isApi = path.StartsWithSegments("/api");
        var isHealth = path.Equals("/api/health", StringComparison.OrdinalIgnoreCase);
        var host = ctx.Request.Host.Value ?? "";

        if (!IsLoopback(ctx.Connection.RemoteIpAddress) || !_hosts.Contains(host))
        {
            LogRejectedHost(host);
            if (isApi)
                await ApiError.WriteAsync(ctx, StatusCodes.Status403Forbidden, ErrorCodes.DesktopAccessDenied, Messages.Desktop.AccessDenied);
            else
                await ApiError.WriteAsync(ctx, StatusCodes.Status400BadRequest, ErrorCodes.HostNotAllowed,
                    Messages.Request.HostNotAllowed.With(Truncate(ctx.Request.Host.Host, 100)));
            return false;
        }

        if (isApi && !isHealth && !CookieMatches(ctx.Request.Cookies[CookieName]))
        {
            LogMissingCookie();
            await ApiError.WriteAsync(ctx, StatusCodes.Status403Forbidden, ErrorCodes.DesktopAccessDenied, Messages.Desktop.AccessDenied);
            return false;
        }

        return true;
    }

    private bool CookieMatches(string? cookie) =>
        IsWellFormedToken(cookie) && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(cookie!), _token);

    // No connection address only happens for in-memory test servers, which this mode never uses: refused.
    private static bool IsLoopback(IPAddress? address) => address is not null && IPAddress.IsLoopback(address);

    // At most one line per host per 10 minutes, and a bounded number of remembered hosts.
    private void LogRejectedHost(string host)
    {
        var now = _time.GetUtcNow();
        var shown = Truncate(host, 100);
        if (_loggedHosts.TryGetValue(shown, out var last) && now - last < LogInterval) return;
        if (_loggedHosts.Count >= MaxRememberedHosts)
        {
            foreach (var (key, at) in _loggedHosts)
                if (now - at >= LogInterval) _loggedHosts.TryRemove(key, out _);
            if (_loggedHosts.Count >= MaxRememberedHosts) return;
        }
        _loggedHosts[shown] = now;
        _logger.LogWarning("Anfrage an den eingebauten Server abgewiesen: Host „{Host}“ statt {Expected} oder keine lokale Verbindung.",
            shown, _expectedHost);
    }

    // Never logs the cookie value, only that a request came without the window's cookie (at most every 10 minutes).
    private void LogMissingCookie()
    {
        var now = _time.GetUtcNow().UtcTicks;
        var last = Interlocked.Read(ref _lastCookieLogTicks);
        if (last != long.MinValue && now - last < LogInterval.Ticks) return;
        if (Interlocked.CompareExchange(ref _lastCookieLogTicks, now, last) != last) return;
        _logger.LogWarning("API-Anfrage ohne gültiges Fenster-Cookie abgewiesen: sie kam nicht aus dem Klarix-Fenster.");
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}
