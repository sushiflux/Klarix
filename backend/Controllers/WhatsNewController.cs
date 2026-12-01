using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Klarix.Api.Controllers;

// "What's new" for the signed-in user: the entry of the running version, if the user has not seen it yet. Admin lines only go to administrators (decided here, on the server).
[ApiController]
[Route("api/whats-new")]
[Authorize]
public class WhatsNewController(WhatsNewService whatsNew) : ApiControllerBase
{
    private int UserId => UserSecurityCache.UserIdOf(User) ?? 0;
    private bool IsAdmin => User.IsInRole("Administrator") || User.FindFirst("role")?.Value == "Administrator";

    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await whatsNew.GetUnseenAsync(UserId, IsAdmin));

    // For the link from the version display: the latest entries whether seen or not. limit=0 returns every entry of
    // the channel ("Alle Änderungen anzeigen"); otherwise 1 to 100.
    [HttpGet("history")]
    public IActionResult History([FromQuery] int limit = 20)
    {
        if (limit is < 0 or > 100)
            return new ApiErrorResult(StatusCodes.Status400BadRequest, ErrorCodes.ValidationFailed, Messages.Validation.Summary,
                fields: new Dictionary<string, Msg> { ["limit"] = Messages.Validation.ValueRange.With(0, 100) });
        return Ok(whatsNew.GetHistory(IsAdmin, limit));
    }

    // Called when the window is closed. The server records the running version itself.
    [HttpPost("seen")]
    public async Task<IActionResult> MarkSeen()
    {
        await whatsNew.MarkSeenAsync(UserId);
        return NoContent();
    }
}
