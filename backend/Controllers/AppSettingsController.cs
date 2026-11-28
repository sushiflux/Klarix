using Klarix.Api.Data.Models;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Klarix.Api.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/app-settings")]
[Authorize]
public class AppSettingsController(
    AppSettingsService settingsService, ActivityLogService log, UserSecurityCache securityCache,
    MaintenanceMode maintenance, UpdateCheckService updates, ChangelogStore changelogs) : ApiControllerBase
{
    private bool IsAdmin => User.IsInRole("Administrator") || User.FindFirst("role")?.Value == "Administrator";

    // Administrators get every setting; everybody else only what the UI needs (module switches,
    // banner, maintenance notice). The security policy is not theirs to read.
    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var all = await settingsService.GetAllAsync();
        return IsAdmin ? Ok(all) : Ok(AppSettingsService.ForUsers(all));
    }

    [HttpGet("public")]
    [AllowAnonymous]
    public async Task<IActionResult> GetPublic()
    {
        var s = await settingsService.GetAllAsync();
        return Ok(new {
            s.AnnouncementEnabled,
            s.AnnouncementText,
            s.AnnouncementType,
            s.MaintenanceEnabled,
            s.MaintenanceMessage,
        });
    }

    // Includes the instance-wide security policy (password rules, 2FA requirement), so it needs
    // the admin role and step-up re-authentication.
    [HttpPut]
    [Authorize(Policy = Policies.AdminOnly)]
    [RequireStepUp]
    public async Task<IActionResult> Save([FromBody] AppSettingsUpdateRequest req)
    {
        var before = await settingsService.GetAllAsync();
        var dto = req.Merge(before);
        var errors = AppSettingsService.Validate(dto);
        if (errors.Count > 0)
            return new ApiErrorResult(StatusCodes.Status400BadRequest, ErrorCodes.ValidationFailed,
                "Einige Einstellungen sind ungültig. Die Hinweise stehen bei den jeweiligen Feldern.", fields: errors);

        await settingsService.SaveAllAsync(dto);
        var after = await settingsService.GetAllAsync();

        // "2FA required" may have changed for everyone; the maintenance switch must act at once.
        securityCache.InvalidateAll();
        maintenance.Invalidate();

        var userName = User.FindFirst("name")?.Value ?? "";
        var userId   = UserSecurityCache.UserIdOf(User);
        await log.LogAsync(userId, userName, LogActions.SettingsSaved, LogCategories.Admin, detail: ChangedSettings(before, after));
        return Ok();
    }

    // Empties the server-side caches: signed-in users' security state, the maintenance switch,
    // the update-check result and the parsed changelogs. Cheap, and the first thing to try when
    // a changed setting seems not to take effect.
    [HttpPost("flush-cache")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> FlushCache()
    {
        securityCache.InvalidateAll();
        maintenance.Invalidate();
        updates.Flush();
        changelogs.Flush();
        await log.LogAsync(UserSecurityCache.UserIdOf(User), User.FindFirst("name")?.Value ?? "",
            LogActions.CacheFlushed, LogCategories.Admin);
        return NoContent();
    }

    // Names of the settings that changed, for the audit trail. Values are left out on purpose.
    private static string ChangedSettings(AppSettingsDto before, AppSettingsDto after)
    {
        var changed = typeof(AppSettingsDto).GetProperties()
            .Where(p => !Equals(p.GetValue(before), p.GetValue(after)))
            .Select(p => char.ToLowerInvariant(p.Name[0]) + p.Name[1..])
            .ToList();
        return changed.Count == 0 ? "Keine Änderung" : "Geändert: " + string.Join(", ", changed);
    }
}
