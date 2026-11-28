using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public record AppSettingsDto(
    bool   FeatureGoals,
    bool   FeatureDebts,
    bool   FeatureBudgets,
    bool   AnnouncementEnabled,
    string AnnouncementText,
    string AnnouncementType,
    int    SecurityMinPasswordLength,
    bool   SecurityRequireUppercase,
    bool   SecurityRequireNumber,
    bool   SecurityRequire2FA,
    // Added later: a client that does not know them (older frontend) leaves them out of its PUT,
    // and null then means "keep the stored value" instead of silently switching things off.
    bool?   MaintenanceEnabled = null,
    string? MaintenanceMessage = null,
    bool?   UpdateCheckEnabled = null,
    string? UpdateChannel      = null   // auto | release | beta | nightly
);

// Body of PUT /api/app-settings. Every field is optional: a missing or null field keeps the stored
// value (Merge), so a client may send only what it changes and an older client that does not know
// a newer setting cannot switch it off by leaving it out. Validation runs on the merged result.
public record AppSettingsUpdateRequest(
    bool?   FeatureGoals              = null,
    bool?   FeatureDebts              = null,
    bool?   FeatureBudgets            = null,
    bool?   AnnouncementEnabled       = null,
    string? AnnouncementText          = null,
    string? AnnouncementType          = null,
    int?    SecurityMinPasswordLength = null,
    bool?   SecurityRequireUppercase  = null,
    bool?   SecurityRequireNumber     = null,
    bool?   SecurityRequire2FA        = null,
    bool?   MaintenanceEnabled        = null,
    string? MaintenanceMessage        = null,
    bool?   UpdateCheckEnabled        = null,
    string? UpdateChannel             = null)
{
    public AppSettingsDto Merge(AppSettingsDto current) => new(
        FeatureGoals:              FeatureGoals              ?? current.FeatureGoals,
        FeatureDebts:              FeatureDebts              ?? current.FeatureDebts,
        FeatureBudgets:            FeatureBudgets            ?? current.FeatureBudgets,
        AnnouncementEnabled:       AnnouncementEnabled       ?? current.AnnouncementEnabled,
        AnnouncementText:          AnnouncementText          ?? current.AnnouncementText,
        AnnouncementType:          AnnouncementType          ?? current.AnnouncementType,
        SecurityMinPasswordLength: SecurityMinPasswordLength ?? current.SecurityMinPasswordLength,
        SecurityRequireUppercase:  SecurityRequireUppercase  ?? current.SecurityRequireUppercase,
        SecurityRequireNumber:     SecurityRequireNumber     ?? current.SecurityRequireNumber,
        SecurityRequire2FA:        SecurityRequire2FA        ?? current.SecurityRequire2FA,
        MaintenanceEnabled:        MaintenanceEnabled        ?? current.MaintenanceEnabled,
        MaintenanceMessage:        MaintenanceMessage        ?? current.MaintenanceMessage,
        UpdateCheckEnabled:        UpdateCheckEnabled        ?? current.UpdateCheckEnabled,
        UpdateChannel:             UpdateChannel             ?? current.UpdateChannel);
}

// What a signed-in non-admin may read: module switches, the banner and the maintenance notice.
// The security policy and the update settings are administrator business.
public record UserAppSettingsDto(
    bool   FeatureGoals,
    bool   FeatureDebts,
    bool   FeatureBudgets,
    bool   AnnouncementEnabled,
    string AnnouncementText,
    string AnnouncementType,
    bool   MaintenanceEnabled,
    string MaintenanceMessage
);

public record PasswordRules(int MinLength, int MaxLength, bool RequireUppercase, bool RequireNumber);

public class AppSettingsService(IDbContextFactory<AppDbContext> factory)
{
    public static class Keys
    {
        public const string FeatureGoals              = "feature.goals";
        public const string FeatureDebts              = "feature.debts";
        public const string FeatureBudgets            = "feature.budgets";
        public const string AnnouncementEnabled       = "announcement.enabled";
        public const string AnnouncementText          = "announcement.text";
        public const string AnnouncementType          = "announcement.type";
        public const string SecurityMinPasswordLength = "security.minPasswordLength";
        public const string SecurityRequireUppercase  = "security.requireUppercase";
        public const string SecurityRequireNumber     = "security.requireNumber";
        public const string SecurityRequire2FA        = "security.require2FA";
        public const string MaintenanceEnabled        = "maintenance.enabled";
        public const string MaintenanceMessage        = "maintenance.message";
        public const string UpdateCheckEnabled        = "update.checkEnabled";
        public const string UpdateChannel             = "update.channel";
    }

    public static readonly string[] AnnouncementTypes = ["info", "warning", "error"];
    public static readonly string[] UpdateChannels    = ["auto", "release", "beta", "nightly"];
    public const int MinPasswordLengthFloor = 8;
    public const int AnnouncementTextMax    = 500;
    public const int MaintenanceMessageMax  = 500;

    public async Task<AppSettingsDto> GetAllAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var settings = await db.SystemSettings.ToListAsync();

        string Get(string key, string def = "") =>
            settings.FirstOrDefault(s => s.Key == key)?.Value ?? def;
        bool GetBool(string key, bool def = true) =>
            Get(key, def ? "true" : "false") == "true";
        int GetInt(string key, int def) =>
            int.TryParse(Get(key, def.ToString()), out var v) ? v : def;

        return new AppSettingsDto(
            FeatureGoals:              GetBool(Keys.FeatureGoals),
            FeatureDebts:              GetBool(Keys.FeatureDebts),
            FeatureBudgets:            GetBool(Keys.FeatureBudgets),
            AnnouncementEnabled:       GetBool(Keys.AnnouncementEnabled, false),
            AnnouncementText:          Get(Keys.AnnouncementText),
            AnnouncementType:          Get(Keys.AnnouncementType, "info"),
            // A stored value below the floor (set before the limit existed) is read as the floor,
            // so a weak policy cannot linger in the database.
            SecurityMinPasswordLength: Math.Clamp(GetInt(Keys.SecurityMinPasswordLength, 8),
                                                  MinPasswordLengthFloor, Klarix.Api.Security.FieldRules.PasswordMaxLength),
            SecurityRequireUppercase:  GetBool(Keys.SecurityRequireUppercase, false),
            SecurityRequireNumber:     GetBool(Keys.SecurityRequireNumber, false),
            SecurityRequire2FA:        GetBool(Keys.SecurityRequire2FA, false),
            MaintenanceEnabled:        GetBool(Keys.MaintenanceEnabled, false),
            MaintenanceMessage:        Get(Keys.MaintenanceMessage),
            UpdateCheckEnabled:        GetBool(Keys.UpdateCheckEnabled, true),
            UpdateChannel:             Get(Keys.UpdateChannel, "auto")
        );
    }

    public static UserAppSettingsDto ForUsers(AppSettingsDto s) => new(
        s.FeatureGoals, s.FeatureDebts, s.FeatureBudgets,
        s.AnnouncementEnabled, s.AnnouncementText, s.AnnouncementType,
        s.MaintenanceEnabled ?? false, s.MaintenanceMessage ?? "");

    // Field messages for a rejected save (key = camelCase property name), empty when valid.
    // Checked on the server because the API accepts requests from anywhere, not only the settings page.
    public static Dictionary<string, string> Validate(AppSettingsDto dto)
    {
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);
        if (dto.SecurityMinPasswordLength < MinPasswordLengthFloor ||
            dto.SecurityMinPasswordLength > Klarix.Api.Security.FieldRules.PasswordMaxLength)
            errors["securityMinPasswordLength"] =
                $"Die Mindestlänge muss zwischen {MinPasswordLengthFloor} und {Klarix.Api.Security.FieldRules.PasswordMaxLength} Zeichen liegen.";
        if (!AnnouncementTypes.Contains(dto.AnnouncementType ?? ""))
            errors["announcementType"] = $"Erlaubt sind: {string.Join(", ", AnnouncementTypes)}.";
        if ((dto.AnnouncementText ?? "").Length > AnnouncementTextMax)
            errors["announcementText"] = $"Höchstens {AnnouncementTextMax} Zeichen erlaubt.";
        else if (dto.AnnouncementEnabled && string.IsNullOrWhiteSpace(dto.AnnouncementText))
            errors["announcementText"] = "Bitte gib einen Text für das Banner ein oder schalte das Banner aus.";
        if ((dto.MaintenanceMessage ?? "").Length > MaintenanceMessageMax)
            errors["maintenanceMessage"] = $"Höchstens {MaintenanceMessageMax} Zeichen erlaubt.";
        if (dto.UpdateChannel is not null && !UpdateChannels.Contains(dto.UpdateChannel))
            errors["updateChannel"] = $"Erlaubt sind: {string.Join(", ", UpdateChannels)}.";
        return errors;
    }

    // Password policy as handed to the frontend (GET /api/auth/rules) — the same values
    // ValidatePasswordAsync enforces, so live validation in the browser matches the server.
    public async Task<PasswordRules> GetPasswordRulesAsync()
    {
        var s = await GetAllAsync();
        return new PasswordRules(s.SecurityMinPasswordLength, Klarix.Api.Security.FieldRules.PasswordMaxLength,
            s.SecurityRequireUppercase, s.SecurityRequireNumber);
    }

    public async Task<string?> ValidatePasswordAsync(string? password)
    {
        password ??= "";
        var s = await GetAllAsync();
        if (password.Length > Klarix.Api.Security.FieldRules.PasswordMaxLength)
            return $"Passwort darf höchstens {Klarix.Api.Security.FieldRules.PasswordMaxLength} Zeichen lang sein.";
        if (password.Length < s.SecurityMinPasswordLength)
            return $"Passwort muss mindestens {s.SecurityMinPasswordLength} Zeichen lang sein.";
        if (s.SecurityRequireUppercase && !password.Any(char.IsUpper))
            return "Passwort muss mindestens einen Großbuchstaben enthalten.";
        if (s.SecurityRequireNumber && !password.Any(char.IsDigit))
            return "Passwort muss mindestens eine Zahl enthalten.";
        return null;
    }

    public async Task SaveAllAsync(AppSettingsDto dto)
    {
        await using var db = await factory.CreateDbContextAsync();

        var updates = new Dictionary<string, string>
        {
            [Keys.FeatureGoals]              = dto.FeatureGoals ? "true" : "false",
            [Keys.FeatureDebts]              = dto.FeatureDebts ? "true" : "false",
            [Keys.FeatureBudgets]            = dto.FeatureBudgets ? "true" : "false",
            [Keys.AnnouncementEnabled]       = dto.AnnouncementEnabled ? "true" : "false",
            [Keys.AnnouncementText]          = (dto.AnnouncementText ?? "").Trim(),
            [Keys.AnnouncementType]          = dto.AnnouncementType,
            [Keys.SecurityMinPasswordLength] = dto.SecurityMinPasswordLength.ToString(),
            [Keys.SecurityRequireUppercase]  = dto.SecurityRequireUppercase ? "true" : "false",
            [Keys.SecurityRequireNumber]     = dto.SecurityRequireNumber ? "true" : "false",
            [Keys.SecurityRequire2FA]        = dto.SecurityRequire2FA ? "true" : "false",
        };
        // Optional (newer) settings: null keeps whatever is stored.
        if (dto.MaintenanceEnabled is { } maintenance) updates[Keys.MaintenanceEnabled] = maintenance ? "true" : "false";
        if (dto.MaintenanceMessage is { } maintenanceMessage) updates[Keys.MaintenanceMessage] = maintenanceMessage.Trim();
        if (dto.UpdateCheckEnabled is { } updateCheck) updates[Keys.UpdateCheckEnabled] = updateCheck ? "true" : "false";
        if (dto.UpdateChannel is { } updateChannel) updates[Keys.UpdateChannel] = updateChannel;

        var existing = await db.SystemSettings
            .Where(s => updates.Keys.Contains(s.Key))
            .ToListAsync();

        foreach (var (key, value) in updates)
        {
            var setting = existing.FirstOrDefault(s => s.Key == key);
            if (setting is null)
                db.SystemSettings.Add(new SystemSetting { Key = key, Value = value });
            else
                setting.Value = value;
        }

        await db.SaveChangesAsync();
    }
}
