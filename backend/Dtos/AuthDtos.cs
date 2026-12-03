using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Klarix.Api.Localization;
using Klarix.Api.Security;

namespace Klarix.Api.Dtos;

// Login fields are capped generously (not at the creation limits) so accounts created before
// the limits existed keep working; the cap only bounds the BCrypt work per request.
public record LoginRequest(
    [StringLength(256, ErrorMessage = ModelMsg.MaxLen)] string Username,
    [StringLength(1024, ErrorMessage = ModelMsg.MaxLen)] string Password);

public record SetupRequest(
    [StringLength(FieldRules.UsernameMaxLength, ErrorMessage = ModelMsg.MaxLen)] string Username,
    [StringLength(FieldRules.PasswordMaxLength, ErrorMessage = ModelMsg.MaxLen)] string Password,
    [StringLength(FieldRules.DisplayNameMaxLength, ErrorMessage = ModelMsg.MaxLen)] string DisplayName,
    // Required on the server (checked by the setup endpoint), not sent by the Windows program.
    [StringLength(FieldRules.CodeMaxLength, ErrorMessage = ModelMsg.MaxLen)] string? SetupCode);

public record LoginResponse(string Token, int UserId, string Username, string DisplayName, string Role, bool MustChangePassword, bool ShowCountdown, bool MustSetup2FA);

public record VerifyTwoFactorRequest(
    [StringLength(FieldRules.TokenMaxLength, ErrorMessage = ModelMsg.MaxLen)] string TwoFactorToken,
    [StringLength(FieldRules.CodeMaxLength, ErrorMessage = ModelMsg.MaxLen)] string Code);

public record WebAuthnLoginBeginRequest(
    [StringLength(FieldRules.TokenMaxLength, ErrorMessage = ModelMsg.MaxLen)] string TwoFactorToken);

// AssertionResponse arrives as a raw JsonElement, not as AuthenticatorAssertionRawResponse — see
// WebAuthnJson.FromWireJson for why (the global JSON enum configuration would otherwise make
// parsing fail with a JsonException).
public record WebAuthnLoginCompleteRequest(
    [StringLength(FieldRules.TokenMaxLength, ErrorMessage = ModelMsg.MaxLen)] string TwoFactorToken,
    [StringLength(FieldRules.TokenMaxLength, ErrorMessage = ModelMsg.MaxLen)] string CeremonyKey,
    JsonElement AssertionResponse);

public record PasskeyLoginCompleteRequest(
    [StringLength(FieldRules.TokenMaxLength, ErrorMessage = ModelMsg.MaxLen)] string CeremonyKey,
    JsonElement AssertionResponse);

// Step-up re-authentication: password, plus the TOTP (or a recovery) code when TOTP is enabled.
public record StepUpRequest(
    [StringLength(1024, ErrorMessage = ModelMsg.MaxLen)] string Password,
    [StringLength(FieldRules.CodeMaxLength, ErrorMessage = ModelMsg.MaxLen)] string? Code = null);

public record StepUpResponse(string StepUpToken, int ExpiresInSeconds);
