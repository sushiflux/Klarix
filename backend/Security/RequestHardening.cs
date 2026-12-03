using System.Net;
using Klarix.Api.Localization;

namespace Klarix.Api.Security;

public static class RequestHardening
{
    // Every state-changing API request must carry this header. A cross-site form or fetch cannot
    // set a custom header without a CORS preflight, and the API answers no preflight (no CORS),
    // so the header proves the request came from Klarix's own frontend.
    public const string CsrfHeaderName  = "X-Klarix-Request";
    public const string CsrfHeaderValue = "1";

    private static readonly HashSet<string> SafeMethods =
        new(StringComparer.OrdinalIgnoreCase) { "GET", "HEAD", "OPTIONS", "TRACE" };

    // The frontend self-hosts its fonts, so no external style or font host is allowed.
    private const string HtmlCsp =
        "default-src 'self'; " +
        "script-src 'self'; " +
        "style-src 'self' 'unsafe-inline'; " +
        "font-src 'self' data:; " +
        "img-src 'self' data: blob:; " +
        "connect-src 'self'; " +
        "object-src 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self'; " +
        "frame-ancestors 'none'";

    private const string ApiCsp = "default-src 'none'; frame-ancestors 'none'";

    private const string PermissionsPolicy =
        "accelerometer=(), camera=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), " +
        "payment=(), usb=(), interest-cohort=(), " +
        "publickey-credentials-create=(self), publickey-credentials-get=(self)";

    // Server edition: the Host allowlist decides which host names may reach the app.
    public static IApplicationBuilder UseRequestHardening(this IApplicationBuilder app, HostAllowlist hosts) =>
        app.UseRequestHardening(ctx => AdmitByAllowlistAsync(ctx, hosts));

    // admit decides whether the request may reach the app at all (Host allowlist on the server, the window guard in the
    // Windows program); it writes the refusal itself and returns false. Security headers are set either way, the CSRF rule
    // applies after it.
    public static IApplicationBuilder UseRequestHardening(this IApplicationBuilder app, Func<HttpContext, Task<bool>> admit) =>
        app.Use(async (ctx, next) =>
        {
            var isApi = ctx.Request.Path.StartsWithSegments("/api");

            ctx.Response.OnStarting(() =>
            {
                var h = ctx.Response.Headers;
                h["X-Content-Type-Options"]       = "nosniff";
                h["X-Frame-Options"]              = "DENY";
                h["Referrer-Policy"]              = "no-referrer";
                h["Cross-Origin-Opener-Policy"]   = "same-origin";
                h["Cross-Origin-Resource-Policy"] = "same-origin";
                h["Permissions-Policy"]           = PermissionsPolicy;
                h["Content-Security-Policy"]      = isApi ? ApiCsp : HtmlCsp;
                if (isApi) h.CacheControl = "no-store";
                h.Remove("Server");
                h.Remove("X-Powered-By");
                return Task.CompletedTask;
            });

            if (!await admit(ctx)) return;

            if (isApi && !SafeMethods.Contains(ctx.Request.Method) &&
                ctx.Request.Headers[CsrfHeaderName] != CsrfHeaderValue)
            {
                await ApiError.WriteAsync(ctx, StatusCodes.Status403Forbidden, ErrorCodes.CsrfHeaderMissing,
                    Messages.Request.CsrfHeaderMissing.With(CsrfHeaderName));
                return;
            }

            await next();
        });

    internal static async Task<bool> AdmitByAllowlistAsync(HttpContext ctx, HostAllowlist hosts)
    {
        var host = ctx.Request.Host.Host;
        // The health probe (Docker) answers a static body and is exempt: a probe
        // may address the machine by a name the operator has not listed yet.
        var isHealth = ctx.Request.Path.Equals("/api/health", StringComparison.OrdinalIgnoreCase);
        if (isHealth || hosts.IsAllowed(host)) return true;
        await ApiError.WriteAsync(ctx, StatusCodes.Status400BadRequest, ErrorCodes.HostNotAllowed,
            Messages.Request.HostNotAllowed.With(Truncate(host, 100)));
        return false;
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}

// Host allowlist against DNS rebinding. A rebinding attack makes the victim's browser send the
// attacker's own domain name in the Host header while the TCP connection goes to Klarix, so the
// check only has to reject unknown *names*: IP literals and localhost are always fine (a browser
// that addresses Klarix by IP did so on purpose). Every other hostname must be listed in
// ALLOWED_HOSTS (comma or semicolon separated, "*.example.com" allows subdomains).
public sealed class HostAllowlist
{
    private readonly HashSet<string> _exact = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _suffixes = [];

    public IReadOnlyCollection<string> Configured { get; }

    public HostAllowlist(IConfiguration config, ILogger<HostAllowlist> logger)
    {
        var raw = config["ALLOWED_HOSTS"] ?? config["AllowedHostnames"] ?? "";
        var entries = raw.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var list = new List<string>();
        foreach (var e in entries)
        {
            var entry = e.TrimEnd('.').ToLowerInvariant();
            if (entry == "*")
            {
                logger.LogWarning("ALLOWED_HOSTS: Der Eintrag \"*\" wird ignoriert, er würde die Host-Prüfung abschalten.");
                continue;
            }
            if (entry.StartsWith("*.", StringComparison.Ordinal)) _suffixes.Add(entry[1..]);
            else _exact.Add(entry);
            list.Add(entry);
        }
        Configured = list;
    }

    public bool IsAllowed(string host)
    {
        if (string.IsNullOrEmpty(host)) return false;
        host = host.TrimEnd('.');
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
            return true;
        if (IPAddress.TryParse(host.Trim('[', ']'), out _)) return true;
        if (_exact.Contains(host)) return true;
        foreach (var s in _suffixes)
            if (host.EndsWith(s, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
