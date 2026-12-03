using System.Security.Claims;
using Fido2NetLib;
using Klarix.Api.Data.Models;
using Klarix.Api.Desktop;
using Klarix.Api.Dtos;
using Klarix.Api.Hosting;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    AuthService authSvc,
    TokenService tokenSvc,
    RefreshTokenService refreshSvc,
    TwoFactorService twoFactorSvc,
    TwoFactorLoginStateService twoFactorStates,
    WebAuthnService webAuthnSvc,
    AppSettingsService appSettings,
    UserService userSvc,
    SetupCodeService setupCode,
    AccountThrottle throttle,
    StepUpService stepUp,
    EditionContext edition,
    ActivityLogService log) : ApiControllerBase
{
    public const string RefreshCookieName = "klarix_refresh";
    public const string RefreshCookiePath = "/api/auth";

    // Transition for the product rename: browsers of installations that ran before the rename
    // still hold the refresh cookie under this name (30-day lifetime; v2026.0.38 set it with Secure=true on path
    // /api/auth). Reading it keeps those sessions alive; every rotation hands out the new cookie and expires this
    // one. Remove together with the other Legacy* fallbacks in a release that ships at least 30 days after the first
    // release that sets the new name.
    public const string LegacyRefreshCookieName = "fluxo_refresh";

    private string ClientIpAddress => ClientIp.Address(HttpContext);

    // The refresh token of this request: the current cookie, else the one under the former name.
    internal static string? ReadRefreshCookie(HttpRequest request) =>
        request.Cookies[RefreshCookieName] is { Length: > 0 } current
            ? current
            : request.Cookies[LegacyRefreshCookieName];

    // Secure follows the actual scheme: behind a TLS proxy Request.IsHttps is true because
    // X-Forwarded-Proto is accepted from configured proxies (TRUSTED_PROXIES). On plain HTTP
    // (e.g. direct LAN access by IP) the cookie still works instead of being dropped silently.
    // A request that still carried the cookie under the former name gets that one expired in the same response.
    internal static void SetRefreshCookie(HttpContext ctx, string raw)
    {
        ctx.Response.Cookies.Append(RefreshCookieName, raw, new CookieOptions
        {
            HttpOnly = true,
            Secure   = ctx.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path     = RefreshCookiePath,
            Expires  = DateTimeOffset.UtcNow.AddDays(30),
        });
        if (ctx.Request.Cookies.ContainsKey(LegacyRefreshCookieName))
            ExpireLegacyRefreshCookie(ctx);
    }

    // Expires the cookie under the former name, once with and once without the Secure flag. The old release always
    // wrote it with Secure=true, and a Secure cookie is only replaced by a Secure Set-Cookie; the variant without the
    // flag covers a cookie that was stored without it. Both are written as raw header values because
    // Response.Cookies keeps only one Set-Cookie per name, which would drop one of the two.
    private static void ExpireLegacyRefreshCookie(HttpContext ctx)
    {
        foreach (var secure in new[] { true, false })
        {
            var expired = new Microsoft.Net.Http.Headers.SetCookieHeaderValue(LegacyRefreshCookieName, "")
            {
                Expires  = DateTimeOffset.UnixEpoch,
                Path     = RefreshCookiePath,
                HttpOnly = true,
                Secure   = secure,
                SameSite = Microsoft.Net.Http.Headers.SameSiteMode.Strict,
            };
            ctx.Response.Headers.Append(Microsoft.Net.Http.Headers.HeaderNames.SetCookie, expired.ToString());
        }
    }

    // Ends the cookie under both names: the session is over, whichever name the browser holds.
    private void ClearRefreshCookie()
    {
        Response.Cookies.Delete(RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure   = Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path     = RefreshCookiePath,
        });
        ExpireLegacyRefreshCookie(HttpContext);
    }

    private async Task<IActionResult> IssueTokensAsync(ApplicationUser user)
    {
        var issued     = await tokenSvc.CreateTokenAsync(user);
        var refreshRaw = await refreshSvc.IssueAsync(user.Id, ClientIpAddress);
        SetRefreshCookie(HttpContext, refreshRaw);
        return Ok(new LoginResponse(issued.Token, user.Id, user.Username, user.DisplayName, user.Role,
            user.MustChangePassword, user.CountdownEnabled, issued.MustSetup2FA));
    }

    private static IActionResult Locked(TimeSpan remaining) =>
        TooManyRequestsError(ErrorCodes.AccountLocked,
            Messages.Auth.AccountLocked.With(Messages.Units.Minutes(AccountThrottle.MinutesCount(remaining))), remaining);

    // ── First-run setup ───────────────────────────────────────

    // Only the file name is sent, not the server path: the instance is still unclaimed and anyone
    // can ask. The code and the full path are in the server log (SetupCodeService).
    // codeRequired is false in the Windows program, which needs no setup code (see Setup).
    [HttpGet("setup-required")]
    public async Task<IActionResult> SetupRequired()
    {
        var required = await authSvc.IsSetupRequiredAsync();
        var codeRequired = edition.SetupCodeRequired;
        return Ok(new { required, codeRequired, codeFile = required && codeRequired ? SetupCodeService.FileName : null });
    }

    // The first account becomes administrator. On the server only with the one-time code from the data folder. In the
    // Windows program without a code: only a request from the program's own window (per-run cookie, DesktopGuard) gets
    // here at all, and only the Windows user who started the program has that window. Either way "nobody there yet" is
    // checked again inside the serializable transaction that creates the account, so two requests cannot both win.
    [HttpPost("setup")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Setup([FromBody] SetupRequest req)
    {
        if (edition.SetupCodeRequired && string.IsNullOrEmpty(req.SetupCode))
            return new ApiErrorResult(StatusCodes.Status400BadRequest, ErrorCodes.ValidationFailed, Messages.Validation.Summary,
                fields: new Dictionary<string, Msg> { ["setupCode"] = Messages.Validation.RequiredMissing });
        if (!await authSvc.IsSetupRequiredAsync())
            return Fail(StatusCodes.Status409Conflict, ErrorCodes.SetupAlreadyDone,
                Messages.Auth.SetupAlreadyDone);
        if (edition.SetupCodeRequired)
        {
            if (!setupCode.IsAvailable)
                return Fail(StatusCodes.Status503ServiceUnavailable, ErrorCodes.SetupCodeUnavailable,
                    Messages.Auth.SetupCodeFileMissing.With(SetupCodeService.FileName));
            if (!setupCode.Verify(req.SetupCode))
                return BadRequestError(ErrorCodes.SetupCodeInvalid,
                    // A program with no console window has no log to read, so the file is named first and the log only for the container platforms.
                    Messages.Auth.SetupCodeWrong.With(SetupCodeService.FileName));
        }

        var (user, error) = await userSvc.CreateInitialAdminAsync(req.Username, req.Password, req.DisplayName);
        if (user is null) return Fail(error!);

        setupCode.Consume();
        await log.LogAsync(user.Id, user.Username, LogActions.AdminSetup, LogCategories.Admin,
            detail: edition.SetupCodeRequired ? "Erster Administrator über den Setup-Code angelegt" : "Erster Administrator im Windows-Programm angelegt");
        await log.LogAsync(user.Id, user.Username, LogActions.LoginSuccess, LogCategories.Auth);
        return await IssueTokensAsync(user);
    }

    // Input rules for live validation in the browser. One source with the server checks
    // (FieldRules, AppSettingsService.ValidatePasswordAsync); anonymous because the setup and
    // forced-password-change screens need it too.
    [HttpGet("rules")]
    public async Task<IActionResult> Rules()
    {
        var pw = await appSettings.GetPasswordRulesAsync();
        return Ok(new
        {
            password = pw,
            username = new
            {
                minLength = 1,
                maxLength = FieldRules.UsernameMaxLength,
                pattern   = FieldRules.UsernamePatternClient,
                patternFlags = "u",
                // In the language of the request (Accept-Language); the rest of this answer has no texts.
                patternMessage = Messages.Auth.UsernamePatternHint.In(Language),
                // The client applies pattern and lengths to the value after trim() and normalize("NFKC"),
                // exactly like the server, so it is never stricter (fullwidth or decomposed input passes).
                // The mixed-script rule is checked by the server only (400 user.username_mixed_scripts).
                normalization = "NFKC",
            },
            displayName = new { maxLength = FieldRules.DisplayNameMaxLength },
            email       = new { maxLength = FieldRules.EmailMaxLength },
            name        = new { maxLength = FieldRules.NameMaxLength },
            text        = new { maxLength = FieldRules.TextMaxLength },
            maxIdsPerRequest = FieldRules.MaxIdsPerRequest,
        });
    }

    // ── Login ─────────────────────────────────────────────────

    [HttpPost("login")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        var throttleKey = "login:" + FieldRules.NormalizeUsername(req.Username ?? "");
        if (throttle.LockedFor(throttleKey) is { } locked) return Locked(locked);

        var user = await authSvc.ValidateAsync(req.Username ?? "", req.Password ?? "");
        if (user is null)
        {
            var nowLocked = throttle.RegisterFailure(throttleKey);
            await log.LogAsync(null, Truncate(req.Username ?? "", FieldRules.UsernameMaxLength), LogActions.LoginFailed, LogCategories.Error);
            if (nowLocked is { } l)
            {
                await log.LogAsync(null, Truncate(req.Username ?? "", FieldRules.UsernameMaxLength), LogActions.LoginLockout, LogCategories.Error,
                    detail: $"Sperre für {AccountThrottle.Minutes(l)} Minuten nach {AccountThrottle.MaxFailures} Fehlversuchen");
                return Locked(l);
            }
            return UnauthorizedError(ErrorCodes.InvalidCredentials, Messages.Auth.InvalidCredentials);
        }
        throttle.Reset(throttleKey);

        // Where passkeys are unavailable (the Windows program) a stored security key cannot be used, so it is not offered
        // as a second factor; TOTP still is.
        var hasStoredPasskey = await webAuthnSvc.HasAnyAsync(user.Id);
        var hasWebAuthn = edition.PasskeysAvailable && hasStoredPasskey;

        // Two-factor must never get weaker in the program: an account whose only second factor is a passkey would otherwise
        // sign in with the password alone. It is refused with a message that says how to continue.
        if (!edition.PasskeysAvailable && hasStoredPasskey && !user.TwoFactorEnabled)
        {
            await log.LogAsync(user.Id, user.Username, LogActions.LoginFailed, LogCategories.Error,
                detail: "Anmeldung im Windows-Programm abgelehnt: Der einzige zweite Faktor ist ein Passkey");
            return Fail(StatusCodes.Status403Forbidden, ErrorCodes.PasskeyOnlyUnavailable, Messages.Auth.PasskeyOnlyUnavailable);
        }

        if (user.TwoFactorEnabled || hasWebAuthn)
        {
            var methods = new List<string>();
            if (user.TwoFactorEnabled) methods.Add("totp");
            if (hasWebAuthn) methods.Add("webauthn");

            var twoFaToken = twoFactorStates.Create(user.Id);
            return Ok(new { twoFactorRequired = true, twoFactorToken = twoFaToken, methods });
        }

        await log.LogAsync(user.Id, user.Username, LogActions.LoginSuccess, LogCategories.Auth);
        return await IssueTokensAsync(user);
    }

    [HttpPost("login/verify-2fa")]
    [EnableRateLimiting(RateLimitPolicies.TwoFactor)]
    public async Task<IActionResult> VerifyTwoFactor([FromBody] VerifyTwoFactorRequest req)
    {
        var userId = twoFactorStates.Peek(req.TwoFactorToken);
        if (userId is null)
            return UnauthorizedError(ErrorCodes.TwoFactorSessionExpired, Messages.Auth.SignInExpired);

        var throttleKey = "2fa:" + userId.Value;
        if (throttle.LockedFor(throttleKey) is { } locked)
        {
            twoFactorStates.Consume(req.TwoFactorToken);
            return Locked(locked);
        }

        var user = await authSvc.GetByIdAsync(userId.Value);
        if (user is null) return UnauthorizedError(ErrorCodes.TwoFactorSessionExpired, Messages.Auth.SignInExpired);

        if (!await twoFactorSvc.VerifyAsync(user.Id, req.Code))
        {
            await log.LogAsync(user.Id, user.Username, LogActions.LoginFailed, LogCategories.Error);
            var nowLocked = throttle.RegisterFailure(throttleKey);
            var left = twoFactorStates.RegisterFailure(req.TwoFactorToken);
            if (nowLocked is { } l)
            {
                twoFactorStates.Consume(req.TwoFactorToken);
                await log.LogAsync(user.Id, user.Username, LogActions.LoginLockout, LogCategories.Error,
                    detail: $"Zweiter Faktor: Sperre für {AccountThrottle.Minutes(l)} Minuten nach {AccountThrottle.MaxFailures} Fehlversuchen");
                return Locked(l);
            }
            if (left == 0)
                return UnauthorizedError(ErrorCodes.TwoFactorSessionExpired, Messages.Auth.TooManyWrongCodes);
            return UnauthorizedError(ErrorCodes.TwoFactorInvalid, Messages.Auth.CodeInvalidAttemptsLeft.With(left));
        }

        throttle.Reset(throttleKey);
        twoFactorStates.Consume(req.TwoFactorToken);
        await log.LogAsync(user.Id, user.Username, LogActions.LoginSuccess, LogCategories.Auth);
        return await IssueTokensAsync(user);
    }

    [HttpPost("login/webauthn/begin")]
    [RequiresPasskeys]
    [EnableRateLimiting(RateLimitPolicies.TwoFactor)]
    public async Task<IActionResult> BeginWebAuthnLogin([FromBody] WebAuthnLoginBeginRequest req)
    {
        var userId = twoFactorStates.Peek(req.TwoFactorToken);
        if (userId is null)
            return UnauthorizedError(ErrorCodes.TwoFactorSessionExpired, Messages.Auth.SignInExpired);

        var (options, ceremonyKey) = await webAuthnSvc.BeginLoginAssertionAsync(userId.Value);
        return Ok(new { options = WebAuthnJson.ToWireJson(options), ceremonyKey });
    }

    [HttpPost("login/webauthn/complete")]
    [RequiresPasskeys]
    [EnableRateLimiting(RateLimitPolicies.TwoFactor)]
    public async Task<IActionResult> CompleteWebAuthnLogin([FromBody] WebAuthnLoginCompleteRequest req)
    {
        var userId = twoFactorStates.Peek(req.TwoFactorToken);
        if (userId is null)
            return UnauthorizedError(ErrorCodes.TwoFactorSessionExpired, Messages.Auth.SignInExpired);

        var assertionResponse = WebAuthnJson.TryFromWireJson<AuthenticatorAssertionRawResponse>(req.AssertionResponse);
        if (assertionResponse is null)
            return BadRequestError(ErrorCodes.WebAuthnFailed, Messages.Auth.SecurityKeyResponseBroken);

        var result = await webAuthnSvc.CompleteAssertionAsync(req.CeremonyKey, assertionResponse);
        if (!result.Success || result.UserId != userId)
        {
            await log.LogAsync(userId, "(WebAuthn)", LogActions.LoginFailed, LogCategories.Error);
            if (twoFactorStates.RegisterFailure(req.TwoFactorToken) == 0)
                return UnauthorizedError(ErrorCodes.TwoFactorSessionExpired, Messages.Auth.TooManyFailedAttempts);
            return Fail(StatusCodes.Status401Unauthorized, ErrorCodes.WebAuthnFailed,
                result.Error ?? Messages.Auth.SecurityKeyNotAccepted, result.Cause);
        }

        var user = await authSvc.GetByIdAsync(userId.Value);
        if (user is null) return UnauthorizedError(ErrorCodes.TwoFactorSessionExpired, Messages.Auth.SignInExpired);

        twoFactorStates.Consume(req.TwoFactorToken);
        await log.LogAsync(user.Id, user.Username, LogActions.LoginSuccess, LogCategories.Auth);
        return await IssueTokensAsync(user);
    }

    // Passwordless login — deliberately without twoFactorToken/password: the server does not know
    // the user at the start and identifies them only via the CredentialId lookup in
    // CompleteAssertionAsync (discoverable credential, see WebAuthnService). The passkey proves
    // possession plus user verification, so it satisfies an instance-wide 2FA requirement.
    [HttpPost("login/passkey/begin")]
    [RequiresPasskeys]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> BeginPasskeyLogin()
    {
        var (options, ceremonyKey) = await webAuthnSvc.BeginPasswordlessAssertionAsync();
        return Ok(new { options = WebAuthnJson.ToWireJson(options), ceremonyKey });
    }

    [HttpPost("login/passkey/complete")]
    [RequiresPasskeys]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> CompletePasskeyLogin([FromBody] PasskeyLoginCompleteRequest req)
    {
        var assertionResponse = WebAuthnJson.TryFromWireJson<AuthenticatorAssertionRawResponse>(req.AssertionResponse);
        if (assertionResponse is null)
            return BadRequestError(ErrorCodes.WebAuthnFailed, Messages.Auth.PasskeyResponseBroken);

        var result = await webAuthnSvc.CompleteAssertionAsync(req.CeremonyKey, assertionResponse);
        if (!result.Success || result.UserId is null)
        {
            await log.LogAsync(null, "(passkey)", LogActions.LoginFailed, LogCategories.Error);
            return Fail(StatusCodes.Status401Unauthorized, ErrorCodes.WebAuthnFailed,
                result.Error ?? Messages.Auth.PasskeyNotAccepted, result.Cause);
        }

        var user = await authSvc.GetByIdAsync(result.UserId.Value);
        if (user is null) return UnauthorizedError(ErrorCodes.WebAuthnFailed, Messages.Auth.PasskeyWithoutAccount);

        await log.LogAsync(user.Id, user.Username, LogActions.LoginSuccess, LogCategories.Auth);
        return await IssueTokensAsync(user);
    }

    // ── Session ───────────────────────────────────────────────

    [HttpPost("refresh")]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    public async Task<IActionResult> Refresh()
    {
        var raw = ReadRefreshCookie(Request);
        if (string.IsNullOrEmpty(raw))
            return UnauthorizedError(ErrorCodes.RefreshMissing, Messages.Auth.RefreshMissing);

        var result = await refreshSvc.RotateAsync(raw, ClientIpAddress);
        if (!result.Success || result.User is null || result.RawToken is null)
        {
            switch (result.Failure)
            {
                case RefreshFailure.Conflict:
                    // Another tab rotated the shared cookie a moment ago; keep the new cookie.
                    return UnauthorizedError(ErrorCodes.RefreshConflict, Messages.Auth.RefreshConflict);
                case RefreshFailure.Reused:
                    ClearRefreshCookie();
                    return UnauthorizedError(ErrorCodes.RefreshReused, Messages.Auth.RefreshReused);
                case RefreshFailure.Expired:
                    ClearRefreshCookie();
                    return UnauthorizedError(ErrorCodes.RefreshInvalid, Messages.Auth.RefreshExpired);
                default:
                    ClearRefreshCookie();
                    return UnauthorizedError(ErrorCodes.RefreshInvalid, Messages.Auth.RefreshInvalid);
            }
        }

        SetRefreshCookie(HttpContext, result.RawToken);
        var issued = await tokenSvc.CreateTokenAsync(result.User, result.SessionVersion);
        return Ok(new { token = issued.Token, mustChangePassword = result.User.MustChangePassword, mustSetup2FA = issued.MustSetup2FA });
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me()
    {
        if (UserSecurityCache.UserIdOf(User) is not { } id)
            return UnauthorizedError(ErrorCodes.Unauthenticated, Messages.Auth.NotSignedIn);
        var user = await authSvc.GetByIdAsync(id);
        if (user is null) return NotFoundError(Messages.Auth.AccountGone);
        return Ok(new { user.Id, user.Username, user.DisplayName });
    }

    // Works without a valid access token on purpose: after more than 15 minutes idle the access
    // token has expired, and a logout that then failed would leave the refresh cookie alive for 30
    // days (httpOnly, only the server can clear it), so the next visitor of a shared computer would
    // be signed in again by the next silent refresh. The refresh cookie identifies the session; the
    // CSRF header (RequestHardening) and SameSite=Strict keep foreign sites from logging anyone
    // out. Always 200 and idempotent, also without or with an unknown cookie.
    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout()
    {
        var raw = ReadRefreshCookie(Request);
        var ended = string.IsNullOrEmpty(raw) ? null : await refreshSvc.RevokeAsync(raw);
        ClearRefreshCookie();

        // The session owner comes from the refresh token; a still valid access token of the same
        // request only serves as a fallback when there is no cookie (e.g. a client without it).
        var userId = ended?.UserId ?? UserSecurityCache.UserIdOf(User);
        if (userId is { } id)
        {
            stepUp.RevokeAllFor(id);
            var username = ended?.Username ?? User.FindFirstValue(ClaimTypes.Name) ?? User.FindFirstValue("name");
            if (ended is not null || username is not null)
                await log.LogAsync(id, username ?? "", LogActions.LogoutSuccess, LogCategories.Auth);
        }
        return Ok();
    }

    // Step-up re-authentication (see StepUpService): the password, plus the TOTP or a recovery
    // code when TOTP is enabled. Returns a 5-minute token for the X-Klarix-StepUp header.
    [HttpPost("step-up")]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    public async Task<IActionResult> StepUp([FromBody] StepUpRequest req)
    {
        if (UserSecurityCache.UserIdOf(User) is not { } id)
            return UnauthorizedError(ErrorCodes.Unauthenticated, Messages.Auth.NotSignedIn);

        var throttleKey = "pw:" + id;
        if (throttle.LockedFor(throttleKey) is { } locked) return Locked(locked);

        var user = await authSvc.GetByIdAsync(id);
        if (user is null) return UnauthorizedError(ErrorCodes.SessionRevoked, Messages.Auth.AccountGone);

        if (!await authSvc.VerifyPasswordAsync(id, req.Password ?? ""))
        {
            await log.LogAsync(id, user.Username, LogActions.StepUpFailed, LogCategories.Error, detail: "Passwort falsch");
            if (throttle.RegisterFailure(throttleKey) is { } l) return Locked(l);
            return Fail(StatusCodes.Status400BadRequest, ErrorCodes.StepUpFailed, Messages.Auth.StepUpPasswordWrong);
        }

        if (user.TwoFactorEnabled)
        {
            if (string.IsNullOrWhiteSpace(req.Code))
                return Fail(StatusCodes.Status400BadRequest, ErrorCodes.StepUpFailed, Messages.Auth.StepUpCodeMissing);
            if (!await twoFactorSvc.VerifyAsync(id, req.Code))
            {
                await log.LogAsync(id, user.Username, LogActions.StepUpFailed, LogCategories.Error, detail: "Zweiter Faktor falsch");
                if (throttle.RegisterFailure(throttleKey) is { } l) return Locked(l);
                return Fail(StatusCodes.Status400BadRequest, ErrorCodes.StepUpFailed, Messages.Auth.StepUpCodeInvalid);
            }
        }

        throttle.Reset(throttleKey);
        return Ok(new StepUpResponse(stepUp.Issue(id), (int)StepUpService.Lifetime.TotalSeconds));
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
