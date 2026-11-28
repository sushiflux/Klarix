using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using Fido2NetLib;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Dtos;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/profile")]
[Authorize]
public class ProfileController(
    IDbContextFactory<AppDbContext> factory,
    AppSettingsService appSettings,
    TwoFactorService twoFactor,
    WebAuthnService webAuthn,
    TokenService tokenSvc,
    RefreshTokenService refreshTokens,
    UserSecurityCache securityCache,
    StepUpService stepUp,
    AccountThrottle throttle,
    ActivityLogService log) : ApiControllerBase
{
    private int    UserId   => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string Username => User.FindFirstValue(ClaimTypes.Name) ?? User.FindFirst("name")?.Value ?? "";

    // Whitelist instead of an enum — an unknown value in the request is ignored (the stored value
    // stays). Must be kept in sync with IconPackId in frontend/src/data/iconPacks.ts.
    private static readonly HashSet<string> AllowedIconPacks =
        new() { "material", "material-symbols", "lucide", "phosphor", "fa-solid" };

    private static IActionResult Locked(TimeSpan remaining) =>
        TooManyRequestsError(ErrorCodes.AccountLocked,
            $"Zu viele falsche Passworteingaben. Bitte in {AccountThrottle.Minutes(remaining)} Minuten erneut versuchen.", remaining);

    private const string AccountGone = "Dein Benutzerkonto existiert nicht mehr.";

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(UserId);
        if (user is null) return NotFoundError(AccountGone);
        return Ok(new ProfileDto(user.Username, user.DisplayName, user.Email, user.PlayDashboardAnimations, user.IconPack));
    }

    [HttpPut]
    public async Task<IActionResult> Update([FromBody] UpdateProfileRequest req)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(UserId);
        if (user is null) return NotFoundError(AccountGone);

        user.DisplayName             = req.DisplayName.Trim();
        user.Email                   = req.Email?.Trim() ?? "";
        user.PlayDashboardAnimations = req.PlayDashboardAnimations;
        if (AllowedIconPacks.Contains(req.IconPack)) user.IconPack = req.IconPack;
        await db.SaveChangesAsync();
        return Ok(new ProfileDto(user.Username, user.DisplayName, user.Email, user.PlayDashboardAnimations, user.IconPack));
    }

    // Own password change: the current password is checked again on the server, then every
    // session of the account ends (other devices log out) and this session continues with the
    // fresh access token and refresh cookie returned here.
    [HttpPut("password")]
    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest req)
    {
        var throttleKey = "pw:" + UserId;
        if (throttle.LockedFor(throttleKey) is { } locked) return Locked(locked);

        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(UserId);
        if (user is null) return NotFoundError(AccountGone);

        if (!BCrypt.Net.BCrypt.Verify(req.CurrentPassword ?? "", user.PasswordHash))
        {
            if (throttle.RegisterFailure(throttleKey) is { } l) return Locked(l);
            return BadRequestError(ErrorCodes.PasswordCurrentWrong, "Das aktuelle Passwort ist falsch.");
        }
        throttle.Reset(throttleKey);

        var pwError = await appSettings.ValidatePasswordAsync(req.NewPassword);
        if (pwError is not null) return BadRequestError(ErrorCodes.PasswordPolicy, pwError);
        if (BCrypt.Net.BCrypt.Verify(req.NewPassword, user.PasswordHash))
            return BadRequestError(ErrorCodes.PasswordPolicy, "Das neue Passwort muss sich vom aktuellen unterscheiden.");

        user.PasswordHash       = BCrypt.Net.BCrypt.HashPassword(req.NewPassword);
        user.MustChangePassword = false;
        user.SessionVersion++;
        await db.SaveChangesAsync();

        await refreshTokens.RevokeAllForUserAsync(user.Id);
        stepUp.RevokeAllFor(user.Id);
        securityCache.Invalidate(user.Id);

        // The refresh cookie is scoped to /api/auth, but a response from any path may set it.
        var refreshRaw = await refreshTokens.IssueAsync(user.Id, ClientIp.Address(HttpContext));
        AuthController.SetRefreshCookie(HttpContext, refreshRaw);
        var issued = await tokenSvc.CreateTokenAsync(user);
        await log.LogAsync(user.Id, user.Username, LogActions.PasswordChanged, LogCategories.Auth, detail: "Eigenes Passwort geändert, andere Sitzungen beendet");
        return Ok(new { token = issued.Token, mustSetup2FA = issued.MustSetup2FA });
    }

    [HttpGet("2fa/status")]
    public async Task<IActionResult> TwoFactorStatus()
    {
        var (enabled, setupPending) = await twoFactor.StatusAsync(UserId);
        return Ok(new { enabled, setupPending });
    }

    // While TOTP is active, starting a new setup needs step-up (password plus the current code):
    // otherwise a stolen access token alone could begin replacing the second factor. The first
    // setup (also the forced one) needs no step-up, there is no second factor to protect yet.
    [HttpPost("2fa/setup")]
    public async Task<IActionResult> TwoFactorSetup()
    {
        if (await twoFactor.IsEnabledAsync(UserId) && !stepUp.IsValid(Request.Headers[StepUpService.HeaderName], UserId))
            return Fail(StatusCodes.Status403Forbidden, ErrorCodes.StepUpRequired,
                "Bitte bestätige die neue Einrichtung mit deinem Passwort und dem aktuellen Code aus deiner Authenticator-App.");
        var result = await twoFactor.SetupAsync(UserId, Username);
        return Ok(new { manualEntryKey = result.ManualEntryKey, qrCodeDataUri = result.QrCodeDataUri });
    }

    [HttpPost("2fa/confirm")]
    [EnableRateLimiting(RateLimitPolicies.TwoFactor)]
    public async Task<IActionResult> TwoFactorConfirm([FromBody] TwoFactorCodeRequest req)
    {
        var result = await twoFactor.ConfirmAsync(UserId, req.Code);
        if (!result.Success) return Fail(result.Error!);
        await log.LogAsync(UserId, Username, LogActions.TwoFactorEnabled, LogCategories.Auth,
            detail: result.Replaced ? "Authenticator-App (TOTP) neu eingerichtet, alte Wiederherstellungscodes ungültig" : "Authenticator-App (TOTP)");
        return Ok(new { recoveryCodes = result.RecoveryCodes });
    }

    [HttpPost("2fa/disable")]
    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    public async Task<IActionResult> TwoFactorDisable([FromBody] TwoFactorDisableRequest req)
    {
        var throttleKey = "pw:" + UserId;
        if (throttle.LockedFor(throttleKey) is { } locked) return Locked(locked);

        var error = await twoFactor.DisableAsync(UserId, req.Password);
        if (error?.Code == ErrorCodes.PasswordCurrentWrong && throttle.RegisterFailure(throttleKey) is { } l)
            return Locked(l);
        if (error is not null) return Fail(error);
        throttle.Reset(throttleKey);
        await log.LogAsync(UserId, Username, LogActions.TwoFactorDisabled, LogCategories.Auth, detail: "Authenticator-App (TOTP)");
        return NoContent();
    }

    [HttpGet("webauthn")]
    public async Task<IActionResult> GetWebAuthnCredentials() =>
        Ok(await webAuthn.GetForUserAsync(UserId));

    // Adding or removing a passkey / security key changes how the account can be signed in to
    // (a discoverable passkey even replaces password plus second factor), so all three steps need
    // step-up re-authentication; one step-up token covers begin and complete.
    [HttpPost("webauthn/register/begin")]
    [RequireStepUp]
    public async Task<IActionResult> BeginWebAuthnRegistration([FromBody] WebAuthnRegisterBeginRequest req)
    {
        var (options, ceremonyKey) = await webAuthn.BeginRegistrationAsync(UserId, req.Discoverable);
        return Ok(new { options = WebAuthnJson.ToWireJson(options), ceremonyKey });
    }

    [HttpPost("webauthn/register/complete")]
    [RequireStepUp]
    public async Task<IActionResult> CompleteWebAuthnRegistration([FromBody] WebAuthnRegisterCompleteRequest req)
    {
        var attestationResponse = WebAuthnJson.TryFromWireJson<AuthenticatorAttestationRawResponse>(req.AttestationResponse);
        if (attestationResponse is null)
            return BadRequestError(ErrorCodes.WebAuthnFailed, "Die Antwort des Sicherheitsschlüssels ist unvollständig oder beschädigt.");

        var result = await webAuthn.CompleteRegistrationAsync(UserId, req.CeremonyKey, attestationResponse, req.Name, req.Discoverable);
        if (!result.Success) return Fail(StatusCodes.Status400BadRequest, ErrorCodes.WebAuthnFailed, result.Error!, result.Cause);
        securityCache.Invalidate(UserId);
        await log.LogAsync(UserId, Username, LogActions.PasskeyAdded, LogCategories.Auth,
            detail: Truncate($"{(req.Discoverable ? "Passkey" : "Sicherheitsschlüssel")}: {req.Name?.Trim()}", ActivityLog.MaxDetail));
        return Ok();
    }

    [HttpDelete("webauthn/{id:int}")]
    [RequireStepUp]
    public async Task<IActionResult> DeleteWebAuthnCredential(int id)
    {
        var removed = await webAuthn.DeleteAsync(UserId, id);
        if (removed is null) return NotFoundError("Passkey oder Sicherheitsschlüssel nicht gefunden.");
        securityCache.Invalidate(UserId);
        await log.LogAsync(UserId, Username, LogActions.PasskeyRemoved, LogCategories.Auth,
            detail: Truncate($"{(removed.IsDiscoverable ? "Passkey" : "Sicherheitsschlüssel")}: {removed.Name}", ActivityLog.MaxDetail));
        return NoContent();
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}

public record TwoFactorCodeRequest(
    [StringLength(FieldRules.CodeMaxLength, ErrorMessage = "Höchstens {1} Zeichen erlaubt.")] string Code);

public record TwoFactorDisableRequest(
    [StringLength(1024, ErrorMessage = "Höchstens {1} Zeichen erlaubt.")] string Password);

public record WebAuthnRegisterBeginRequest(bool Discoverable);

// AttestationResponse arrives as a raw JsonElement — see WebAuthnJson.FromWireJson.
public record WebAuthnRegisterCompleteRequest(
    [StringLength(FieldRules.TokenMaxLength, ErrorMessage = "Höchstens {1} Zeichen erlaubt.")] string CeremonyKey,
    JsonElement AttestationResponse,
    [StringLength(FieldRules.NameMaxLength, ErrorMessage = "Höchstens {1} Zeichen erlaubt.")] string Name,
    bool Discoverable);
