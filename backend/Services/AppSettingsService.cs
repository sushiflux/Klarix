using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Localization;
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
    // How often the server looks for a new version by itself: start | daily | weekly | manual (see
    // AppSettingsService.UpdateCheckFrequencies). The offered channel is no setting any more: it is the
    // channel of the installation (image tag), read only.
    string? UpdateCheckFrequency = null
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
    // updateCheckEnabled and updateChannel (the old settings) are not read any more: an older cached tab that
    // still sends them is ignored without an error.
    string? UpdateCheckFrequency      = null)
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
        UpdateCheckFrequency:      UpdateCheckFrequency      ?? current.UpdateCheckFrequency);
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
        public const string UpdateCheckFrequency      = "update.checkFrequency";
        // The old on/off switch. Only read, once, to turn "off" into the frequency "manual"; never written again.
        public const string LegacyUpdateCheckEnabled  = "update.checkEnabled";
    }

    public static readonly string[] AnnouncementTypes = ["info", "warning", "error"];
    public const string FrequencyStart = "start", FrequencyDaily = "daily", FrequencyWeekly = "weekly", FrequencyManual = "manual";
    public static readonly string[] UpdateCheckFrequencies = [FrequencyStart, FrequencyDaily, FrequencyWeekly, FrequencyManual];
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
            UpdateCheckFrequency:      ResolveUpdateCheckFrequency(
                settings.FirstOrDefault(s => s.Key == Keys.UpdateCheckFrequency)?.Value,
                settings.FirstOrDefault(s => s.Key == Keys.LegacyUpdateCheckEnabled)?.Value)
        );
    }

    // The frequency from the stored values. A stored frequency wins; without one, an old installation that had
    // switched the check off (update.checkEnabled = false) now means "manual", everything else the default "start".
    // A stored value this version does not know is treated like a missing one. Read time only, no data is changed.
    public static string ResolveUpdateCheckFrequency(string? storedFrequency, string? legacyEnabled)
    {
        if (storedFrequency is not null && UpdateCheckFrequencies.Contains(storedFrequency)) return storedFrequency;
        return string.Equals(legacyEnabled, "false", StringComparison.Ordinal) ? FrequencyManual : FrequencyStart;
    }

    public static UserAppSettingsDto ForUsers(AppSettingsDto s) => new(
        s.FeatureGoals, s.FeatureDebts, s.FeatureBudgets,
        s.AnnouncementEnabled, s.AnnouncementText, s.AnnouncementType,
        s.MaintenanceEnabled ?? false, s.MaintenanceMessage ?? "");

    // Field messages for a rejected save (key = camelCase property name), empty when valid.
    // Checked on the server because the API accepts requests from anywhere, not only the settings page.
    public static Dictionary<string, Msg> Validate(AppSettingsDto dto)
    {
        var errors = new Dictionary<string, Msg>(StringComparer.Ordinal);
        if (dto.SecurityMinPasswordLength < MinPasswordLengthFloor ||
            dto.SecurityMinPasswordLength > Klarix.Api.Security.FieldRules.PasswordMaxLength)
            errors["securityMinPasswordLength"] =
                Messages.Settings.MinLengthRange.With(MinPasswordLengthFloor, Klarix.Api.Security.FieldRules.PasswordMaxLength);
        if (!AnnouncementTypes.Contains(dto.AnnouncementType ?? ""))
            errors["announcementType"] = Messages.Settings.AllowedValues.With(string.Join(", ", AnnouncementTypes));
        if ((dto.AnnouncementText ?? "").Length > AnnouncementTextMax)
            errors["announcementText"] = Messages.Validation.MaxLength.With(AnnouncementTextMax);
        else if (dto.AnnouncementEnabled && string.IsNullOrWhiteSpace(dto.AnnouncementText))
            errors["announcementText"] = Messages.Settings.BannerTextRequired;
        if ((dto.MaintenanceMessage ?? "").Length > MaintenanceMessageMax)
            errors["maintenanceMessage"] = Messages.Validation.MaxLength.With(MaintenanceMessageMax);
        if (dto.UpdateCheckFrequency is not null && !UpdateCheckFrequencies.Contains(dto.UpdateCheckFrequency))
            errors["updateCheckFrequency"] = Messages.Update.FrequencyInvalid;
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

    public async Task<Msg?> ValidatePasswordAsync(string? password)
    {
        password ??= "";
        var s = await GetAllAsync();
        if (password.Length > Klarix.Api.Security.FieldRules.PasswordMaxLength)
            return Messages.Password.TooLong.With(Klarix.Api.Security.FieldRules.PasswordMaxLength);
        if (password.Length < s.SecurityMinPasswordLength)
            return Messages.Password.TooShort.With(s.SecurityMinPasswordLength);
        if (s.SecurityRequireUppercase && !password.Any(char.IsUpper))
            return Messages.Password.NeedsUppercase;
        if (s.SecurityRequireNumber && !password.Any(char.IsDigit))
            return Messages.Password.NeedsNumber;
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
        if (dto.UpdateCheckFrequency is { } frequency) updates[Keys.UpdateCheckFrequency] = frequency;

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
