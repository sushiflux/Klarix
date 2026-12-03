using Klarix.Api.Data.Models;
using Klarix.Api.Desktop;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Klarix.Api.Controllers;

// Settings of the Windows program (App-Administration, tab "Programm"): data and log folder, "start with Windows",
// whether this copy can update itself. Administrators only, like every setting of the installation; the program does the
// actual work (registry, Explorer) through IDesktopHost. Does not exist on the server.
[ApiController]
[Route("api/desktop")]
[DesktopOnly]
[Authorize(Policy = Policies.AdminOnly)]
public class DesktopController(IDesktopHost host, DesktopRuntime runtime, ActivityLogService log) : ApiControllerBase
{
    [HttpGet]
    public IActionResult Get()
    {
        var autostart = host.GetAutostart();
        var support = host.UpdateSupport;
        return Ok(new DesktopInfoDto(new DesktopProgramDto(
            runtime.DataDirectory,
            runtime.LogDirectory,
            runtime.InstallationChannel,
            new DesktopAutostartDto(autostart.Enabled, autostart.BlockedByWindows),
            new DesktopUpdatesSupportDto(support == DesktopUpdateSupport.Supported, DesktopTargets.UnsupportedReasonOf(support)))));
    }

    // "Mit Windows starten". Answers the state as Windows sees it afterwards: a block in the Windows settings stays (the
    // program never overrides it), so enabled=true can come back with blockedByWindows=true.
    [HttpPut("autostart")]
    public async Task<IActionResult> SetAutostart([FromBody] DesktopAutostartRequest req)
    {
        if (req.Enabled is not { } enabled)
            return ValidationFailed(OneField("enabled", Messages.Desktop.EnabledNotBoolean));

        AutostartState state;
        try
        {
            host.SetAutostart(enabled);
            state = host.GetAutostart();
        }
        catch (Exception ex)
        {
            return new ApiErrorResult(StatusCodes.Status500InternalServerError, ErrorCodes.DesktopActionFailed, Messages.Desktop.AutostartFailed, ex);
        }

        await log.LogAsync(UserSecurityCache.UserIdOf(User), User.FindFirst("name")?.Value ?? "", LogActions.SettingsSaved,
            LogCategories.Admin, detail: enabled ? "Mit Windows starten: ein" : "Mit Windows starten: aus");
        return Ok(new DesktopAutostartDto(state.Enabled, state.BlockedByWindows));
    }

    // Opens a folder of the program in Explorer, or the Windows startup settings. Only these fixed targets: the request
    // names no path.
    [HttpPost("open")]
    public IActionResult Open([FromBody] DesktopOpenRequest req)
    {
        if (req.Target is null || !DesktopTargets.ByName.TryGetValue(req.Target, out var target))
            return ValidationFailed(OneField("target",
                Messages.Desktop.TargetInvalid.With(string.Join(", ", DesktopTargets.ByName.Keys))));

        try
        {
            host.Open(target);
        }
        catch (Exception ex)
        {
            return new ApiErrorResult(StatusCodes.Status500InternalServerError, ErrorCodes.DesktopActionFailed, Messages.Desktop.OpenFailed, ex);
        }
        return NoContent();
    }

    private static FieldErrors OneField(string field, Msg message)
    {
        var errors = new FieldErrors();
        errors.Add(field, message);
        return errors;
    }
}
