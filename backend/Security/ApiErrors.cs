using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Klarix.Api.Localization;
using Microsoft.AspNetCore.Mvc;

namespace Klarix.Api.Security;

// Stable, machine-readable error codes. The frontend keys behaviour (redirects, re-auth dialogs,
// retry) on these, never on the message text (which follows the Accept-Language of the request),
// so a code must never change meaning once shipped. The full list is mirrored in the API contract for the frontend.
public static class ErrorCodes
{
    // Generic
    public const string BadRequest       = "bad_request";
    public const string ValidationFailed = "validation_failed";
    public const string NotFound         = "not_found";
    public const string Conflict         = "conflict";
    public const string ConcurrentChange = "concurrent_change";
    public const string PayloadTooLarge  = "payload_too_large";
    public const string UnsupportedMedia = "unsupported_media_type";
    public const string MethodNotAllowed = "method_not_allowed";
    public const string RateLimited      = "rate_limited";
    public const string Internal         = "internal_error";
    public const string Forbidden        = "forbidden";

    // Request hardening
    public const string CsrfHeaderMissing = "csrf_header_missing";
    public const string HostNotAllowed    = "host_not_allowed";

    // Windows program (desktop edition)
    public const string DesktopAccessDenied = "desktop.access_denied";   // API request without the window's cookie
    public const string DesktopNotAvailable = "desktop.not_available";   // endpoint that exists only on the server
    public const string DesktopActionFailed = "desktop.action_failed";   // the program could not do what was asked

    // Authentication / session
    public const string Unauthenticated         = "auth.unauthenticated";
    public const string TokenExpired            = "auth.token_expired";
    public const string SessionRevoked          = "auth.session_revoked";
    public const string InvalidCredentials      = "auth.invalid_credentials";
    public const string AccountLocked           = "auth.account_locked";
    public const string AdminRequired           = "auth.admin_required";
    public const string TwoFactorSessionExpired = "auth.two_factor_session_expired";
    public const string TwoFactorInvalid        = "auth.two_factor_invalid";
    public const string WebAuthnFailed          = "auth.webauthn_failed";
    public const string PasskeyOnlyUnavailable  = "auth.passkey_only_unavailable";   // Windows program: the only second factor is a passkey
    public const string RefreshMissing          = "auth.refresh_missing";
    public const string RefreshInvalid          = "auth.refresh_invalid";
    public const string RefreshReused           = "auth.refresh_reused";
    public const string RefreshConflict         = "auth.refresh_conflict";
    public const string PasswordChangeRequired  = "auth.password_change_required";
    public const string TwoFactorSetupRequired  = "auth.two_factor_setup_required";
    public const string StepUpRequired          = "auth.step_up_required";
    public const string StepUpFailed            = "auth.step_up_failed";

    // First-run setup
    public const string SetupAlreadyDone     = "setup.already_done";
    public const string SetupCodeInvalid     = "setup.code_invalid";
    public const string SetupCodeUnavailable = "setup.code_unavailable";

    // Passwords / users / 2FA
    public const string PasswordPolicy        = "password.policy";
    public const string PasswordCurrentWrong  = "password.current_wrong";
    public const string UsernameTaken         = "user.username_taken";
    public const string UsernameInvalid       = "user.username_invalid";
    public const string UsernameMixedScripts  = "user.username_mixed_scripts";
    public const string RoleInvalid           = "user.role_invalid";
    public const string LastAdmin             = "user.last_admin";
    public const string SelfDelete            = "user.self_delete";
    public const string TwoFactorNoSetup      = "two_factor.no_setup_pending";
    public const string TwoFactorRequiredByAdmin = "two_factor.required_by_admin";
    public const string TwoFactorBlockedByPasskey = "two_factor.blocked_by_passkey";   // Windows program: turning TOTP off would leave a passkey-only account that cannot sign in

    // Domain
    public const string ForeignReference      = "reference.not_owned";
    public const string TransactionLocked     = "transaction.locked";
    public const string CategoryRule          = "category.rule_violation";
    public const string BudgetSubcategory     = "budget.subcategory";
    public const string ThresholdInvalid      = "threshold.invalid";
    public const string BankSyncFailed        = "bank.sync_failed";
    public const string BankUnreachable       = "bank.unreachable";
    public const string BankTimeout           = "bank.timeout";
    public const string BankTlsFailed         = "bank.tls_failed";
    public const string BankHttpError         = "bank.http_error";
    public const string BankInvalidResponse   = "bank.invalid_response";
    public const string BankRejected          = "bank.rejected";
    public const string BankCredentialsUnreadable = "bank.credentials_unreadable";
    public const string BankUrlNotAllowed     = "bank.url_not_allowed";

    // Update check and one-click update (the codes of the check itself, update.source_not_found and the like, are
    // written by UpdateCheckService into its status)
    public const string UpdatePlatformManual   = "update.platform_manual";
    public const string UpdateUpdaterUnavailable = "update.updater_unavailable";
    public const string UpdateUpdaterOutdated  = "update.updater_outdated";
    public const string UpdateNotAvailable     = "update.not_available";
    public const string UpdateTargetMismatch   = "update.target_mismatch";
    public const string UpdateBusy             = "update.busy";
    public const string UpdateRunningWork      = "update.running_work";
    public const string UpdateRequestFailed    = "update.request_failed";
    // Only inside run.error (a request nobody claimed), never an HTTP answer of its own
    public const string UpdateUpdaterNotResponding = "update.updater_not_responding";

    // Updates of the Windows program (the program's own download and install, see DesktopUpdateCoordinator)
    public const string UpdateDesktopNotSupported   = "update.desktop.not_supported";
    public const string UpdateDesktopDownloadFailed = "update.desktop.download_failed";
    public const string UpdateDesktopChecksumFailed = "update.desktop.checksum_failed";
    public const string UpdateDesktopNoPackage      = "update.desktop.no_package";
    public const string UpdateDesktopDowngradeRefused = "update.desktop.downgrade_refused";
    public const string UpdateDesktopInProgress     = "update.desktop.in_progress";
    public const string UpdateDesktopBackupFailed   = "update.desktop.backup_failed";
    public const string UpdateDesktopRunningWork    = "update.desktop.running_work";
    public const string UpdateDesktopApplyFailed    = "update.desktop.apply_failed";

    // Instance state set by an administrator
    public const string FeatureDisabled       = "feature.disabled";
    public const string Maintenance           = "maintenance";

    // Backups of the SQLite database
    public const string BackupBusy            = "backup.busy";
    public const string BackupDiskSpace       = "backup.disk_space";
    public const string BackupFailed          = "backup.failed";
}

// An error a service reports: stable code, text in every language (see Msg) and the HTTP status.
public sealed record AppError(string Code, Msg Message, int Status = StatusCodes.Status400BadRequest);

public sealed record ApiErrorBody(
    string Code,
    string Message,
    string ErrorId,
    string? Details = null,
    IReadOnlyDictionary<string, string>? Fields = null);

public static class ApiError
{
    public const string LoggerCategory = "Klarix.Api.Errors";
    public const int DefaultRetryAfterSeconds = 60;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // Umlauts stay readable when an error is copied from the network tab or a log. HTML-
        // sensitive characters are still escaped; responses are application/json, never HTML.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
    };

    // Short enough to read out over the phone, long enough to be unique in a log file.
    public static string NewErrorId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(5));

    private static bool IsAdmin(HttpContext ctx) =>
        ctx.User.Identity?.IsAuthenticated == true &&
        (ctx.User.IsInRole("Administrator") || ctx.User.FindFirst("role")?.Value == "Administrator");

    // Single writer for every error response of the API (controllers, middleware, auth events,
    // rate limiter). The raw exception only goes to the server log, referenced by the error id;
    // "details" with the raw text is added for administrators only (multi-user server rule).
    // The message and the field messages are written in the language of the request
    // (Accept-Language, German as the fallback); the operator log lines stay German.
    public static async Task WriteAsync(
        HttpContext ctx, int status, string code, Msg message,
        Exception? exception = null, IReadOnlyDictionary<string, Msg>? fields = null,
        string? errorId = null, int? retryAfterSeconds = null)
    {
        errorId ??= NewErrorId();
        var logger = ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(LoggerCategory);
        // 503 answers an administrator or the setup state caused on purpose (maintenance mode, missing
        // setup code file) are state reports, not failures: no error-level line for them.
        if (status == StatusCodes.Status503ServiceUnavailable && exception is null)
            logger.Log(code == ErrorCodes.Maintenance ? LogLevel.Information : LogLevel.Warning,
                "Fehler-ID {ErrorId}: {Status} {Code} bei {Method} {Path}",
                errorId, status, code, ctx.Request.Method, ctx.Request.Path.Value);
        else if (status >= 500)
            logger.LogError(exception, "Fehler-ID {ErrorId}: {Status} {Code} bei {Method} {Path}",
                errorId, status, code, ctx.Request.Method, ctx.Request.Path.Value);
        else if (exception is not null)
            logger.LogWarning(exception, "Fehler-ID {ErrorId}: {Status} {Code} bei {Method} {Path}",
                errorId, status, code, ctx.Request.Method, ctx.Request.Path.Value);
        else
            // An expired 15-minute access token and the two-tab refresh race are the normal refresh
            // flow (the frontend renews silently), not failures: Debug keeps them out of the
            // operator's log. Every other 4xx stays at Information.
            logger.Log(code is ErrorCodes.TokenExpired or ErrorCodes.RefreshConflict ? LogLevel.Debug : LogLevel.Information,
                "Fehler-ID {ErrorId}: {Status} {Code} bei {Method} {Path}",
                errorId, status, code, ctx.Request.Method, ctx.Request.Path.Value);

        if (ctx.Response.HasStarted) return;

        var details = exception is not null && IsAdmin(ctx)
            ? $"{exception.GetType().FullName}: {exception.Message}"
            : null;

        var language = UiLanguages.Resolve(ctx);
        ctx.Response.StatusCode = status;
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Response.Headers.ContentLanguage = UiLanguages.Code(language);
        ctx.Response.Headers.Append("Vary", UiLanguages.HeaderName);
        // Every 429 tells the client how long to wait. An explicit value wins, then a header a
        // caller already set (rate limiter), and only as a last resort a conservative default, so
        // no 429 can leave without the header the contract promises.
        if (status == StatusCodes.Status429TooManyRequests)
        {
            if (retryAfterSeconds is { } wait)
                ctx.Response.Headers.RetryAfter = Math.Max(1, wait).ToString(System.Globalization.CultureInfo.InvariantCulture);
            else if (!ctx.Response.Headers.ContainsKey("Retry-After"))
                ctx.Response.Headers.RetryAfter = DefaultRetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        ctx.Response.ContentType = "application/json; charset=utf-8";
        await ctx.Response.WriteAsJsonAsync(
            new ApiErrorBody(code, message.In(language), errorId, details,
                fields?.ToDictionary(f => f.Key, f => f.Value.In(language), StringComparer.Ordinal)), JsonOptions,
            "application/json; charset=utf-8");
    }
}

public sealed class ApiErrorResult(
    int status, string code, Msg message,
    Exception? exception = null, IReadOnlyDictionary<string, Msg>? fields = null,
    int? retryAfterSeconds = null, string? errorId = null) : IActionResult
{
    public int Status { get; } = status;
    public string Code { get; } = code;

    public Task ExecuteResultAsync(ActionContext context) =>
        ApiError.WriteAsync(context.HttpContext, Status, Code, message, exception, fields, errorId, retryAfterSeconds);
}

// Base class for all API controllers: one way to produce an error response, so no controller
// can drift back into ad-hoc { message } / { error } / plain-string bodies.
public abstract class ApiControllerBase : ControllerBase
{
    // The language of this request's Accept-Language header; only for responses that carry texts in
    // their data (errors choose their language themselves, see ApiError.WriteAsync).
    protected UiLanguage Language => UiLanguages.Resolve(HttpContext);

    protected static IActionResult Fail(int status, string code, Msg message, Exception? exception = null) =>
        new ApiErrorResult(status, code, message, exception);

    protected static IActionResult Fail(AppError error, Exception? exception = null) =>
        new ApiErrorResult(error.Status, error.Code, error.Message, exception);

    // 429 with the Retry-After header (whole seconds, rounded up) the contract requires.
    protected static IActionResult TooManyRequestsError(string code, Msg message, TimeSpan retryAfter) =>
        new ApiErrorResult(StatusCodes.Status429TooManyRequests, code, message,
            retryAfterSeconds: (int)Math.Ceiling(retryAfter.TotalSeconds));

    protected static IActionResult BadRequestError(string code, Msg message) =>
        new ApiErrorResult(StatusCodes.Status400BadRequest, code, message);

    // 400 validation_failed with one message per field (same body as automatic model validation).
    protected static IActionResult ValidationFailed(FieldErrors errors) =>
        new ApiErrorResult(StatusCodes.Status400BadRequest, ErrorCodes.ValidationFailed,
            Messages.Validation.Summary, fields: errors.Fields);

    protected static IActionResult NotFoundError(Msg message) =>
        new ApiErrorResult(StatusCodes.Status404NotFound, ErrorCodes.NotFound, message);

    protected static IActionResult ForbiddenError(string code, Msg message) =>
        new ApiErrorResult(StatusCodes.Status403Forbidden, code, message);

    protected static IActionResult UnauthorizedError(string code, Msg message) =>
        new ApiErrorResult(StatusCodes.Status401Unauthorized, code, message);
}
