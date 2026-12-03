using Klarix.Api.Desktop;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Klarix.Api.Controllers;

// The program's own update, for administrators: retry a failed download, install now, install when the program closes. The
// check itself and the state stay in GET /api/updates and POST /api/updates/check (field "desktop"). The package is downloaded
// by itself as soon as a check finds one; nothing here installs without a request. Does not exist on the server.
//
// Installing software is a sensitive action: "restart" and "apply-on-exit" need the same password re-check (step-up, header
// X-Klarix-StepUp) as the server's one-click update, so a stolen 15-minute access token alone cannot make the program install a
// package. The download (retry of a failed download) installs nothing and needs none. The order is: authorization (401, 403
// admin_required), CSRF header, step-up (403 auth.step_up_required), then what the request asks for (409 and so on). A body that does not
// bind at all is rejected by model binding first (400 validation_failed); that reveals nothing.
[ApiController]
[Route("api/updates/desktop")]
[DesktopOnly]
[Authorize(Policy = Policies.AdminOnly)]
[EnableRateLimiting(RateLimitPolicies.Sensitive)]
public class DesktopUpdatesController(DesktopUpdateCoordinator updates, UpdateCheckService checks) : ApiControllerBase
{
    // "Erneut versuchen" after a failed download. 200 with the state.
    [HttpPost("download")]
    public async Task<IActionResult> Download() =>
        await Answer(updates.Retry(), StatusCodes.Status200OK);

    // "Jetzt neu starten": the backup, then the program closes, installs and starts again. 202 with the state: the program is
    // closing, the page should show "Update wird installiert" until it goes.
    [HttpPost("restart")]
    [RequireStepUp]
    public async Task<IActionResult> Restart([FromBody] DesktopRestartRequest? req, CancellationToken cancellationToken)
    {
        var outcome = await updates.RestartAsync(req?.ConfirmRunningWork ?? false, UserSecurityCache.UserIdOf(User), UserName, cancellationToken);
        return await Answer(outcome, StatusCodes.Status202Accepted);
    }

    // "Beim Beenden installieren" (true) / "Vormerkung aufheben" (false). 200 with the state.
    [HttpPut("apply-on-exit")]
    [RequireStepUp]
    public async Task<IActionResult> ApplyOnExit([FromBody] DesktopApplyOnExitRequest req)
    {
        if (req.Enabled is not { } enabled)
        {
            var errors = new FieldErrors();
            errors.Add("enabled", Messages.UpdateDesktop.EnabledNotBoolean);
            return ValidationFailed(errors);
        }
        return await Answer(await updates.SetApplyOnExitAsync(enabled, UserSecurityCache.UserIdOf(User), UserName), StatusCodes.Status200OK);
    }

    private string UserName => User.FindFirst("name")?.Value ?? "";

    private async Task<IActionResult> Answer(DesktopUpdateOutcome outcome, int successStatus)
    {
        if (outcome.Error is { } error)
            return new ApiErrorResult(error.Status, error.Code, error.Message, outcome.Exception, errorId: outcome.ErrorId);
        return StatusCode(successStatus, await checks.GetStatusAsync(Language));
    }
}
