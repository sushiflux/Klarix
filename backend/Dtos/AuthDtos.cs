using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Klarix.Api.Security;

namespace Klarix.Api.Dtos;

internal static class Msg
{
    public const string MaxLen = "Höchstens {1} Zeichen erlaubt.";
}

// Login fields are capped generously (not at the creation limits) so accounts created before
// the limits existed keep working; the cap only bounds the BCrypt work per request.
public record LoginRequest(
    [StringLength(256, ErrorMessage = Msg.MaxLen)] string Username,
    [StringLength(1024, ErrorMessage = Msg.MaxLen)] string Password);

public record SetupRequest(
    [StringLength(FieldRules.UsernameMaxLength, ErrorMessage = Msg.MaxLen)] string Username,
    [StringLength(FieldRules.PasswordMaxLength, ErrorMessage = Msg.MaxLen)] string Password,
    [StringLength(FieldRules.DisplayNameMaxLength, ErrorMessage = Msg.MaxLen)] string DisplayName,
    [StringLength(FieldRules.CodeMaxLength, ErrorMessage = Msg.MaxLen)] string SetupCode);

public record LoginResponse(string Token, int UserId, string Username, string DisplayName, string Role, bool MustChangePassword, bool ShowCountdown, bool MustSetup2FA);

public record VerifyTwoFactorRequest(
    [StringLength(FieldRules.TokenMaxLength, ErrorMessage = Msg.MaxLen)] string TwoFactorToken,
    [StringLength(FieldRules.CodeMaxLength, ErrorMessage = Msg.MaxLen)] string Code);

public record WebAuthnLoginBeginRequest(
    [StringLength(FieldRules.TokenMaxLength, ErrorMessage = Msg.MaxLen)] string TwoFactorToken);

// AssertionResponse arrives as a raw JsonElement, not as AuthenticatorAssertionRawResponse — see
// WebAuthnJson.FromWireJson for why (the global JSON enum configuration would otherwise make
// parsing fail with a JsonException).
public record WebAuthnLoginCompleteRequest(
    [StringLength(FieldRules.TokenMaxLength, ErrorMessage = Msg.MaxLen)] string TwoFactorToken,
    [StringLength(FieldRules.TokenMaxLength, ErrorMessage = Msg.MaxLen)] string CeremonyKey,
    JsonElement AssertionResponse);

public record PasskeyLoginCompleteRequest(
    [StringLength(FieldRules.TokenMaxLength, ErrorMessage = Msg.MaxLen)] string CeremonyKey,
    JsonElement AssertionResponse);

// Step-up re-authentication: password, plus the TOTP (or a recovery) code when TOTP is enabled.
public record StepUpRequest(
    [StringLength(1024, ErrorMessage = Msg.MaxLen)] string Password,
    [StringLength(FieldRules.CodeMaxLength, ErrorMessage = Msg.MaxLen)] string? Code = null);

public record StepUpResponse(string StepUpToken, int ExpiresInSeconds);
