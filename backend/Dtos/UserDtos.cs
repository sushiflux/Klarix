using System.ComponentModel.DataAnnotations;
using Klarix.Api.Localization;
using Klarix.Api.Security;

namespace Klarix.Api.Dtos;

public record UserDto(int Id, string Username, string DisplayName, string Email, string Role, DateTime CreatedAt, DateTime? LastLoginAt, bool MustChangePassword,
    bool CountdownEnabled, string? CountdownItemsJson);
public record UserLookupDto(int Id, string Username, string DisplayName);

public record CreateUserRequest(
    [StringLength(FieldRules.UsernameMaxLength, ErrorMessage = ModelMsg.MaxLen)] string Username,
    [StringLength(FieldRules.PasswordMaxLength, ErrorMessage = ModelMsg.MaxLen)] string Password,
    [StringLength(FieldRules.DisplayNameMaxLength, ErrorMessage = ModelMsg.MaxLen)] string DisplayName,
    [StringLength(FieldRules.EmailMaxLength, ErrorMessage = ModelMsg.MaxLen)] string? Email,
    [StringLength(32, ErrorMessage = ModelMsg.MaxLen)] string Role = "Benutzer",
    // The admin knows the initial password, so the new user replaces it at first sign-in
    // unless the admin explicitly opts out.
    bool MustChangePassword = true);

public record UpdateUserRequest(
    [StringLength(FieldRules.DisplayNameMaxLength, ErrorMessage = ModelMsg.MaxLen)] string DisplayName,
    [StringLength(FieldRules.EmailMaxLength, ErrorMessage = ModelMsg.MaxLen)] string? Email,
    [StringLength(32, ErrorMessage = ModelMsg.MaxLen)] string Role,
    bool MustChangePassword = false,
    bool CountdownEnabled = false,
    [StringLength(20_000, ErrorMessage = ModelMsg.MaxLen)] string? CountdownItemsJson = null);

public record CountdownDto(bool Enabled, string? ItemsJson);

public record ResetPasswordRequest(
    [StringLength(FieldRules.PasswordMaxLength, ErrorMessage = ModelMsg.MaxLen)] string NewPassword);

public record ProfileDto(string Username, string DisplayName, string Email, bool PlayDashboardAnimations, string IconPack);

public record UpdateProfileRequest(
    [StringLength(FieldRules.DisplayNameMaxLength, ErrorMessage = ModelMsg.MaxLen)] string DisplayName,
    [StringLength(FieldRules.EmailMaxLength, ErrorMessage = ModelMsg.MaxLen)] string? Email,
    bool PlayDashboardAnimations,
    [StringLength(20, ErrorMessage = ModelMsg.MaxLen)] string IconPack);

public record ChangePasswordRequest(
    [StringLength(1024, ErrorMessage = ModelMsg.MaxLen)] string CurrentPassword,
    [StringLength(FieldRules.PasswordMaxLength, ErrorMessage = ModelMsg.MaxLen)] string NewPassword);
