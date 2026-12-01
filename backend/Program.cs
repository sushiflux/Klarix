using System.Collections.Concurrent;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Klarix.Api.Data;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Klarix.Api.Versioning;
using libfintx.Globals;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Console;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// ── Database provider ─────────────────────────────────────
// PostgreSQL only. An old configuration with DB_PROVIDER=mssql/sqlserver (or any unknown value) must stop here with one
// specific line, never fall back to PostgreSQL with settings that were meant for another server.
if (DbProviders.StartupProblem(builder.Configuration["DB_PROVIDER"]) is { } providerProblem)
{
    Console.Error.WriteLine($"[Klarix] {providerProblem}");
    Environment.ExitCode = 1;
    return;
}
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

// ── Secrets ───────────────────────────────────────────────
// Refuse to run with missing or publicly known secrets (forged admin tokens, readable bank PINs).
// Development is exempt so a throwaway local setup can still start; it gets the same warnings.
var secretProblems = SecretsGuard.Problems(builder.Configuration);
if (secretProblems.Count > 0)
{
    foreach (var p in secretProblems) Console.Error.WriteLine($"[Klarix] {p}");
    if (!builder.Environment.IsDevelopment())
    {
        Console.Error.WriteLine("[Klarix] Start abgebrochen: Jwt__Secret und Encryption__Key müssen zufällige Werte mit mindestens " +
                                $"{SecretsGuard.MinLength} Zeichen sein (z. B. erzeugt mit: openssl rand -base64 48).");
        Environment.ExitCode = 1;
        return;
    }
    Console.Error.WriteLine("[Klarix] Entwicklung: Werte einmalig im Secret-Speicher ablegen, z. B. " +
                            "dotnet user-secrets set \"Jwt:Secret\" \"<32+ Zeichen>\" (ebenso Encryption:Key und ConnectionStrings:DefaultConnection), " +
                            "oder die Umgebung über start.ps1 setzen lassen.");
}

// ── Logging ───────────────────────────────────────────────
builder.Logging.ClearProviders();
builder.Logging.AddConsole(o => o.FormatterName = "klarix");
builder.Logging.AddFilter(StartupLogGate.ConnectionCategory, StartupLogGate.Allow);
builder.Logging.AddConsoleFormatter<Klarix.Api.KlarixLogFormatter, ConsoleFormatterOptions>(o =>
    o.TimestampFormat = "HH:mm:ss ");

// ── Kestrel / IIS limits ──────────────────────────────────
// The API takes small JSON bodies only (largest: bulk id lists, capped at 1000 ids). 1 MB is far
// above every legitimate request and keeps oversized bodies from tying up memory.
const long MaxRequestBodyBytes = 1024 * 1024;
builder.WebHost.ConfigureKestrel(o =>
{
    o.AddServerHeader = false;
    o.Limits.MaxRequestBodySize = MaxRequestBodyBytes;
});
builder.Services.Configure<IISServerOptions>(o => o.MaxRequestBodySize = MaxRequestBodyBytes);

// ── DataProtection Keys persistieren ─────────────────────
var dataRoot = builder.Configuration["DATA_PATH"]
    ?? (builder.Environment.IsDevelopment()
        ? Path.Combine(builder.Environment.ContentRootPath, ".data")
        : "/data");
var keysPath = Path.Combine(dataRoot, "keys");
Directory.CreateDirectory(keysPath);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
    // Fixed for good: the application name is part of the key derivation of ASP.NET Core data protection, so a
    // changed name would make everything protected under the old one unreadable. (Nothing is protected with it today,
    // but the name must not change by accident, see DataProtectionApplicationNameTests.)
    .SetApplicationName("fluxo");
builder.Services.AddSingleton(new DataPaths(dataRoot));

// ── Database ──────────────────────────────────────────────
{
    var postgresConnStr = PostgresConnection.FromSettings(builder.Configuration)
        ?? builder.Configuration.GetConnectionString("DefaultConnection");
    builder.Services.AddDbContextFactory<PostgresAppDbContext>(opts =>
        opts.UseNpgsql(postgresConnStr, o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));
    builder.Services.AddSingleton<IDbContextFactory<AppDbContext>, DelegatingDbContextFactory<PostgresAppDbContext>>();
}

// ── JWT Auth ──────────────────────────────────────────────
// Set by OnTokenValidated when a signature-valid token no longer matches the database, so the
// challenge can tell "session revoked" apart from "not signed in" / "expired".
const string AuthFailureItem = "klarix.authfail";

var jwt = builder.Configuration.GetSection("Jwt");
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer           = true,
            ValidateAudience         = true,
            ValidateLifetime         = true,
            ValidateIssuerSigningKey = true,
            // The former issuer/audience stay valid for one release: access tokens (15 minutes) that were issued before
            // the product rename carry them, and an installation whose own settings still name them keeps working.
            // Same signing key, so this accepts nothing a foreign party could forge.
            ValidIssuers             = new[] { jwt["Issuer"], TokenService.LegacyIssuer }.Where(s => !string.IsNullOrEmpty(s)).ToArray(),
            ValidAudiences           = new[] { jwt["Audience"], TokenService.LegacyAudience }.Where(s => !string.IsNullOrEmpty(s)).ToArray(),
            ValidAlgorithms          = [SecurityAlgorithms.HmacSha256],
            ClockSkew                = TimeSpan.FromSeconds(30),
            IssuerSigningKey         = new SymmetricSecurityKey(
                                           Encoding.UTF8.GetBytes(jwt["Secret"] ?? ""))
        };
        o.Events = new JwtBearerEvents
        {
            // The token is only a claim; the database decides. A password change, admin reset,
            // role change or deleted account bumps/removes the session version, which ends every
            // access token at once instead of after its 15-minute lifetime.
            OnTokenValidated = async ctx =>
            {
                var principal = ctx.Principal!;
                var cache  = ctx.HttpContext.RequestServices.GetRequiredService<UserSecurityCache>();
                var userId = UserSecurityCache.UserIdOf(principal);
                var info   = userId is { } id ? await cache.GetAsync(id) : null;

                // Tokens issued before session versions existed carry no "sv" claim; they match
                // version 0, which every account has until its first security-relevant change.
                var tokenSv   = int.TryParse(principal.FindFirstValue(UserSecurityCache.SessionVersionClaim), out var v) ? v : 0;
                var tokenRole = principal.FindFirstValue(ClaimTypes.Role) ?? principal.FindFirstValue("role");

                if (info is null || info.SessionVersion != tokenSv || !string.Equals(info.Role, tokenRole, StringComparison.Ordinal))
                {
                    ctx.HttpContext.Items[AuthFailureItem] = ErrorCodes.SessionRevoked;
                    ctx.Fail("Session version or role no longer matches the database.");
                    return;
                }
                ctx.HttpContext.Items[SessionEnforcement.InfoItemKey] = info;
            },
            OnChallenge = async ctx =>
            {
                ctx.HandleResponse();
                var code = ctx.HttpContext.Items[AuthFailureItem] as string
                    ?? (ctx.AuthenticateFailure is SecurityTokenExpiredException ? ErrorCodes.TokenExpired : ErrorCodes.Unauthenticated);
                var message = code switch
                {
                    ErrorCodes.TokenExpired   => "Deine Anmeldung ist abgelaufen. Bitte melde dich erneut an.",
                    ErrorCodes.SessionRevoked => "Deine Sitzung wurde beendet, weil sich Passwort, Rolle oder Konto geändert haben. Bitte melde dich erneut an.",
                    _                         => "Bitte melde dich an.",
                };
                ctx.Response.Headers.WWWAuthenticate = "Bearer";
                await ApiError.WriteAsync(ctx.HttpContext, StatusCodes.Status401Unauthorized, code, message);
            },
            OnForbidden = ctx =>
            {
                var adminOnly = ctx.HttpContext.GetEndpoint()?.Metadata
                    .GetOrderedMetadata<IAuthorizeData>()
                    .Any(a => a.Policy == Policies.AdminOnly) == true;
                return adminOnly
                    ? ApiError.WriteAsync(ctx.HttpContext, StatusCodes.Status403Forbidden, ErrorCodes.AdminRequired,
                        "Diese Funktion ist Administratoren vorbehalten.")
                    : ApiError.WriteAsync(ctx.HttpContext, StatusCodes.Status403Forbidden, ErrorCodes.Forbidden,
                        "Dafür fehlt dir die Berechtigung.");
            },
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.AdminOnly, p => p
        .RequireAuthenticatedUser()
        .RequireAssertion(c => c.User.IsInRole("Administrator") || c.User.FindFirst("role")?.Value == "Administrator"));

// ── Rate Limiting ─────────────────────────────────────────
// Per client IP (IPv6 by /64, see ClientIp), QueueLimit 0 → immediate 429 instead of queueing.
// RemoteIpAddress is the real client only behind proxies listed in TRUSTED_PROXIES (see
// UseForwardedHeaders below). The limiter runs before authentication, so per-account limits
// (failed logins, 2FA attempts) live in AccountThrottle instead.
static RateLimitPartition<string> PerIp(HttpContext ctx, string policy, int permits, TimeSpan window) =>
    RateLimitPartition.GetFixedWindowLimiter($"{policy}:{ClientIp.PartitionKey(ctx)}", _ => new FixedWindowRateLimiterOptions
    {
        PermitLimit = permits,
        Window      = window,
        QueueLimit  = 0,
    });

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = async (ctx, _) =>
    {
        var seconds = ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
            ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
            : 60;
        ctx.HttpContext.Response.Headers.RetryAfter = seconds.ToString();
        var wait = seconds >= 90 ? $"{(int)Math.Ceiling(seconds / 60.0)} Minuten" : $"{seconds} Sekunden";
        await ApiError.WriteAsync(ctx.HttpContext, StatusCodes.Status429TooManyRequests, ErrorCodes.RateLimited,
            $"Zu viele Anfragen. Bitte warte {wait} und versuche es dann erneut.");
    };

    o.AddPolicy(RateLimitPolicies.Auth,      ctx => PerIp(ctx, RateLimitPolicies.Auth,      10, TimeSpan.FromMinutes(5)));
    // A 6-digit TOTP has only 10^6 combinations: own limiter, separate from login so one cannot
    // exhaust the other. TwoFactorLoginStateService additionally caps attempts per login.
    o.AddPolicy(RateLimitPolicies.TwoFactor, ctx => PerIp(ctx, RateLimitPolicies.TwoFactor, 10, TimeSpan.FromMinutes(5)));
    // Refresh runs on every page load and after each 15-minute token: generous, but bounded.
    o.AddPolicy(RateLimitPolicies.Refresh,   ctx => PerIp(ctx, RateLimitPolicies.Refresh,   30, TimeSpan.FromMinutes(1)));
    o.AddPolicy(RateLimitPolicies.Sensitive, ctx => PerIp(ctx, RateLimitPolicies.Sensitive, 10, TimeSpan.FromMinutes(5)));

    // Coarse ceiling for the whole API (static files and the health check are exempt).
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        ctx.Request.Path.StartsWithSegments("/api") && !ctx.Request.Path.StartsWithSegments("/api/health")
            ? PerIp(ctx, "api", 600, TimeSpan.FromMinutes(1))
            : RateLimitPartition.GetNoLimiter("unlimited"));
});

// ── Security services ─────────────────────────────────────
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<HostAllowlist>();
builder.Services.AddSingleton<SetupCodeService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<AccountThrottle>();
builder.Services.AddSingleton<StepUpService>();
builder.Services.AddSingleton<UserSecurityCache>();
builder.Services.AddSingleton<MaintenanceMode>();

// ── Version, "What's new", update check ─────────────────
builder.Services.AddSingleton<VersionService>();
builder.Services.AddSingleton<ChangelogStore>();
builder.Services.AddScoped<WhatsNewService>();
builder.Services.AddHttpClient(UpdateCheckService.ClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddSingleton<UpdateCheckService>();
builder.Services.AddHostedService<UpdateCheckBackgroundService>();

// ── App Services ──────────────────────────────────────────
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<RefreshTokenService>();
builder.Services.AddScoped<TwoFactorService>();
builder.Services.AddScoped<WebAuthnService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<TransactionService>();
builder.Services.AddScoped<CategoryService>();
builder.Services.AddScoped<BudgetService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<GoalService>();
builder.Services.AddScoped<DebtService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<AppSettingsService>();
builder.Services.AddScoped<ActivityLogService>();
builder.Services.AddScoped<EncryptionService>();
builder.Services.AddScoped<BankSyncService>();
builder.Services.AddScoped<RecurringSuggestionService>();
builder.Services.AddScoped<AnomalyDetectionService>();
builder.Services.AddSingleton<SyncStateService>();
builder.Services.AddSingleton<TwoFactorLoginStateService>();
builder.Services.AddSingleton<WebAuthnCeremonyStateService>();

// Lokale, kostenlose ML.NET-Kategorievorschläge (ergänzt CategoryMatcher, kein API-Key, keine
// Cloud-Abhängigkeit) — Singleton, da das trainierte Modell pro Nutzer im Prozessspeicher gehalten
// wird (siehe MlCategoryService-Kommentar) und über Requests hinweg wiederverwendet werden soll.
builder.Services.AddSingleton<MlCategoryService>();
builder.Services.AddHostedService<MlTrainingBackgroundService>();

// FinTS-Produkt-Registrierungsnummer (25 Zeichen, von der DK vergeben) für das HKVVB-Segment.
// Ohne eigene Registrierung verwendet libfintx eine öffentliche Test-ID, die von Banken abgelehnt werden kann.
FinTsGlobals.ProductId = Klarix.Api.FinTsProductId.Value;
// SSRF guard for the user-chosen FinTS URL: checked when stored, before every sync and, through the
// egress proxy, at connect time (see FinTsAddressPolicy, FinTsEgressProxy).
builder.Services.AddSingleton<FinTsAddressGuard>(sp => new FinTsAddressGuard(sp.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton<FinTsEgressProxy>();
builder.Services.AddHostedService<FinTsEgressInstaller>();
builder.Services.AddHttpClient();
// BankAutoSyncService (periodischer Hintergrund-Sync) wurde entfernt: Banken mit SCA-Pflicht bei
// (fast) jedem Zugriff (z.B. DKB) lehnen den unbeaufsichtigten Sync ohnehin fast immer mit "Dialog
// abgebrochen" ab (SyncAsync's TANDialog liefert bei Hintergrund-Syncs ohne SyncState automatisch
// "" zurück). Der 10-Minuten-Takt produzierte dadurch nur erfolglose Versuche und Log-Rauschen,
// ohne je wirklich zu synchronisieren. Sync läuft nur noch manuell über den Button in der App (mit
// echter TAN-Eingabe).

builder.Services.AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.PropertyNamingPolicy   = System.Text.Json.JsonNamingPolicy.CamelCase;
        o.JsonSerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
        o.JsonSerializerOptions.ReferenceHandler       = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
        o.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        o.JsonSerializerOptions.Converters.Add(new Klarix.Api.UtcDateTimeConverter());
        // Parser exception texts (type names, paths) stay out of responses.
        o.AllowInputFormatterExceptionMessages = false;
    })
    .ConfigureApiBehaviorOptions(o =>
    {
        // [ApiController] would turn every body-less 4xx result (415, NotFound(), ...) into an RFC 9110
        // ProblemDetails body in English without error code. Suppressed, those results stay body-less and
        // UseStatusCodePages (below) writes the unified { code, message, errorId } shape.
        o.SuppressMapClientErrors = true;
        o.InvalidModelStateResponseFactory = ctx =>
        {
            var bodyParameters = ctx.ActionDescriptor.Parameters
                .Where(p => p.BindingInfo?.BindingSource == Microsoft.AspNetCore.Mvc.ModelBinding.BindingSource.Body)
                .Select(p => p.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var fields = ModelValidation.Fields(ctx.ModelState, bodyParameters);
            var message = fields.Count == 1 && fields.TryGetValue("", out var only)
                ? only
                : "Einige Eingaben sind ungültig. Die Hinweise stehen bei den jeweiligen Feldern.";
            return new ApiErrorResult(StatusCodes.Status400BadRequest, ErrorCodes.ValidationFailed, message, fields: fields);
        };
    });

var app = builder.Build();

// ── Migrate + Seed ────────────────────────────────────────
using (var scope = app.Services.CreateScope())
{
    var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
    var startupLogger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Klarix.Api.Startup");
    await using var db = await factory.CreateDbContextAsync();
    // The first connection attempt of a fresh start may fail while the database is still being created;
    // StartupLogGate keeps that expected EF Core error out of the log. A database that stays unreachable
    // is reported once, with host and database name (never the password), and the start aborts.
    startupLogger.LogInformation("Datenbank wird geprüft und bei Bedarf eingerichtet oder aktualisiert.");
    StartupLogGate.Begin();
    try
    {
        await db.Database.MigrateAsync();
    }
    catch (Exception ex)
    {
        startupLogger.LogCritical(ex, "Die Datenbank ist nicht erreichbar oder die Migration ist fehlgeschlagen ({Target}). Datenbank-Einstellungen und -Server prüfen.",
            $"{db.Database.GetDbConnection().DataSource}, Datenbank {db.Database.GetDbConnection().Database}");
        throw;
    }
    finally
    {
        StartupLogGate.End();
    }
    // Führt BankConnections mit identischem BLZ+Login zusammen (z.B. wenn Einzelkonto und
    // Gemeinschaftskonto derselben Bank bisher als zwei separate Verbindungen angelegt wurden) —
    // braucht EncryptionService zum Entschlüsseln, deshalb ein eigener Schritt statt reines SQL in
    // der Migration selbst (siehe DatabaseSeeder.MergeDuplicateBankConnectionsAsync).
    var encryptionSvc = scope.ServiceProvider.GetRequiredService<EncryptionService>();
    await DatabaseSeeder.MergeDuplicateBankConnectionsAsync(db, encryptionSvc, startupLogger);
    await DatabaseSeeder.NormalizeUsernamesAsync(db, startupLogger);
    await DatabaseSeeder.ReencryptLegacySecretsAsync(db, encryptionSvc, startupLogger);
    // Default payment methods and lenders: once per user (marker Users.DefaultListsSeededAt), so a list
    // a user emptied on purpose stays empty after a restart.
    await DatabaseSeeder.SeedDefaultListsForUnseededUsersAsync(db, startupLogger);
    await DatabaseSeeder.EnsureUnbekanntCategoryAsync(db);
    // Migration von der jetzt entfernten Rolle "Editor" — bestehende Editor-Nutzer werden zu
    // regulären Benutzern, da es die Rolle nicht mehr gibt (Admin-Bereich lebt jetzt in der
    // Haupt-Sidebar, "Kategorien" ist für alle Nutzer sichtbar statt Editor-exklusiv).
    var legacyEditors = db.Users.Where(u => u.Role == "Editor").ToList();
    if (legacyEditors.Count > 0)
    {
        foreach (var u in legacyEditors) u.Role = "Benutzer";
        await db.SaveChangesAsync();
    }

    // First admin: only whoever can read the setup code from the data folder may create it, so a
    // freshly started instance cannot be claimed by the first visitor from the network.
    app.Services.GetRequiredService<SetupCodeService>().EnsureForSetup(setupRequired: !await db.Users.AnyAsync());
}

var hostAllowlist = app.Services.GetRequiredService<HostAllowlist>();
if (hostAllowlist.Configured.Count == 0)
    app.Logger.LogInformation("ALLOWED_HOSTS ist leer: erreichbar nur über localhost oder IP-Adresse. Hostnamen (z. B. hinter einem Reverse Proxy) in ALLOWED_HOSTS eintragen.");

// ── Pipeline ──────────────────────────────────────────────
// Order matters: errors → forwarded headers → host/CSRF/security headers → static files →
// rate limiter → authentication → authorization → forced-flag enforcement → endpoints.

// 1. Last-resort error handler: every failure leaves as the unified JSON error shape, the raw
//    exception only in the server log (and in "details" for administrators).
app.Use(async (ctx, next) =>
{
    try
    {
        await next();
    }
    catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
    {
        await ApiError.WriteAsync(ctx, StatusCodes.Status413PayloadTooLarge, ErrorCodes.PayloadTooLarge,
            $"Die Anfrage ist zu groß (höchstens {MaxRequestBodyBytes / 1024} KB).", ex);
    }
    catch (BadHttpRequestException ex)
    {
        await ApiError.WriteAsync(ctx, StatusCodes.Status400BadRequest, ErrorCodes.BadRequest,
            "Die Anfrage ist ungültig aufgebaut.", ex);
    }
    catch (DbConcurrency.ConcurrentChangeException ex)
    {
        await ApiError.WriteAsync(ctx, StatusCodes.Status409Conflict, ErrorCodes.ConcurrentChange,
            "Die Daten wurden gerade gleichzeitig geändert. Bitte versuche es noch einmal.", ex);
    }
    catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
    {
        // Client went away; nothing to answer.
    }
    catch (Exception ex)
    {
        await ApiError.WriteAsync(ctx, StatusCodes.Status500InternalServerError, ErrorCodes.Internal,
            "Interner Fehler. Bitte versuche es später erneut; mit der Fehler-ID findet der Administrator die Ursache im Server-Log.", ex);
    }
});

// 2. X-Forwarded-For/-Proto are honoured only from loopback and TRUSTED_PROXIES (IPs or CIDR
//    ranges, comma/semicolon/space separated). Trusting everyone would let any client spoof its
//    IP (rate limits, audit log) and the scheme (Secure cookie, WebAuthn origin).
var forwardedHeadersOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
    ForwardLimit     = 1,
};
foreach (var entry in (app.Configuration["TRUSTED_PROXIES"] ?? "")
             .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
{
    if (entry.Contains('/') && System.Net.IPNetwork.TryParse(entry, out var network))
        forwardedHeadersOptions.KnownIPNetworks.Add(network);
    else if (IPAddress.TryParse(entry, out var proxy))
        forwardedHeadersOptions.KnownProxies.Add(proxy);
    else
        app.Logger.LogWarning("TRUSTED_PROXIES: Eintrag „{Entry}“ ist weder IP-Adresse noch CIDR-Bereich und wird ignoriert.", entry);
}
app.UseForwardedHeaders(forwardedHeadersOptions);

// Forwarded headers that survived UseForwardedHeaders came from a source that is not trusted.
// Usually a reverse proxy missing from TRUSTED_PROXIES: say so once per source address, since
// passkeys and Secure cookies depend on the forwarded scheme.
var untrustedProxyWarnings = new ConcurrentDictionary<string, byte>();
app.Use(async (ctx, next) =>
{
    if ((ctx.Request.Headers.ContainsKey("X-Forwarded-For") || ctx.Request.Headers.ContainsKey("X-Forwarded-Proto")) &&
        untrustedProxyWarnings.Count < 100 &&
        untrustedProxyWarnings.TryAdd(ClientIp.Address(ctx), 0))
    {
        app.Logger.LogWarning(
            "X-Forwarded-Header von {Source} ignoriert, die Adresse steht nicht in TRUSTED_PROXIES. Läuft Klarix hinter einem Reverse Proxy, dessen Adresse dort eintragen.",
            ClientIp.Address(ctx));
    }
    await next();
});

// 3. Host allowlist, CSRF header for state-changing API calls, security headers.
app.UseRequestHardening(hostAllowlist);

// 4. Bodiless API status codes (unknown route, wrong method, wrong content type) get the JSON shape too.
app.UseStatusCodePages(async ctx =>
{
    var http = ctx.HttpContext;
    if (!http.Request.Path.StartsWithSegments("/api")) return;
    var (code, message) = http.Response.StatusCode switch
    {
        StatusCodes.Status401Unauthorized     => (ErrorCodes.Unauthenticated, "Bitte melde dich an."),
        StatusCodes.Status403Forbidden        => (ErrorCodes.Forbidden, "Dazu fehlt dir die Berechtigung."),
        StatusCodes.Status404NotFound         => (ErrorCodes.NotFound, "Diese API-Adresse gibt es nicht."),
        StatusCodes.Status409Conflict         => (ErrorCodes.Conflict, "Die Anfrage passt nicht zum aktuellen Stand der Daten."),
        StatusCodes.Status405MethodNotAllowed => (ErrorCodes.MethodNotAllowed, "Diese Methode ist für die API-Adresse nicht erlaubt."),
        StatusCodes.Status415UnsupportedMediaType => (ErrorCodes.UnsupportedMedia, "Erwartet wird JSON (Content-Type: application/json)."),
        StatusCodes.Status413PayloadTooLarge  => (ErrorCodes.PayloadTooLarge, $"Die Anfrage ist zu groß (höchstens {MaxRequestBodyBytes / 1024} KB)."),
        >= 500                                => (ErrorCodes.Internal, "Interner Fehler. Bitte versuche es später erneut."),
        _                                     => (ErrorCodes.BadRequest, "Die Anfrage wurde abgelehnt."),
    };
    await ApiError.WriteAsync(http, http.Response.StatusCode, code, message);
});

// ── Static Files (Frontend) ───────────────────────────────
var frontendPath = app.Configuration["Frontend:Path"] ?? Klarix.Api.FrontendFolder.Resolve(AppContext.BaseDirectory);
frontendPath = Path.GetFullPath(frontendPath);
var hasFrontend = Directory.Exists(frontendPath);
if (hasFrontend)
    app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(frontendPath) });

app.UseRateLimiter();
app.UseAuthentication();
// Maintenance mode: everybody but administrators gets 503 while it is on (sign-in, public notice,
// version and health stay reachable).
app.UseMaintenanceMode();
app.UseAuthorization();
// Must run after authentication: it reads the database state OnTokenValidated stored.
app.UseSessionEnforcement();

app.MapControllers();

// Unauthenticated health endpoint for Docker health checks (see docker-compose.yml).
app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));

// Unknown API routes answer JSON 404 instead of falling through to the SPA's index.html.
app.MapFallback("/api/{**rest}", (HttpContext ctx) =>
    ApiError.WriteAsync(ctx, StatusCodes.Status404NotFound, ErrorCodes.NotFound, "Diese API-Adresse gibt es nicht."));

if (hasFrontend)
    app.MapFallback(() => Results.File(Path.Combine(frontendPath, "index.html"), "text/html"));

app.Run();

// Turns MVC model-state errors into German field messages. Messages set by our own attributes
// (German) pass through; framework defaults (English, possibly with type names) are replaced.
static class ModelValidation
{
    public static Dictionary<string, string> Fields(
        Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary state, IReadOnlySet<string> bodyParameters)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, entry) in state)
        {
            if (entry.Errors.Count == 0) continue;
            var error = entry.Errors[0];
            // An error on the body parameter itself means the body is missing or not valid JSON.
            if (bodyParameters.Contains(key) || key is "" or "$")
            {
                fields[""] = "Die Anfrage enthält kein gültiges JSON.";
                continue;
            }
            fields[FieldName(key)] = Translate(error.ErrorMessage, error.Exception is not null);
        }
        if (fields.Count == 0) fields[""] = "Die Anfrage ist ungültig.";
        return fields;
    }

    // "$.amount" / "Amount" / "req.Amount" / "Items[0].Name" → "amount" / "items[0].name".
    private static string FieldName(string key)
    {
        var k = key.StartsWith("$.", StringComparison.Ordinal) ? key[2..] : key;
        return string.Join('.', k.Split('.').Select(p => p.Length > 0 ? char.ToLowerInvariant(p[0]) + p[1..] : p));
    }

    private static string Translate(string message, bool fromException)
    {
        if (fromException || string.IsNullOrWhiteSpace(message)) return "Ungültiger Wert.";
        if (message.Contains("field is required", StringComparison.Ordinal) || message.Contains("is required.", StringComparison.Ordinal))
            return "Pflichtfeld fehlt.";
        if (message.StartsWith("The ", StringComparison.Ordinal) || message.Contains("JSON", StringComparison.Ordinal) ||
            message.Contains("could not be converted", StringComparison.Ordinal) || message.Contains("is invalid", StringComparison.Ordinal) ||
            message.Contains("non-empty request body", StringComparison.Ordinal))
            return "Ungültiger Wert.";
        return message;
    }
}
