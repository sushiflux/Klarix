using Klarix.Api.Security;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Klarix.Api.Controllers;

// "What's new" for the signed-in user: the changelog entries of the running channel the user has
// not seen yet. Admin lines only go to administrators (decided here, on the server).
[ApiController]
[Route("api/whats-new")]
[Authorize]
public class WhatsNewController(WhatsNewService whatsNew) : ApiControllerBase
{
    private int UserId => UserSecurityCache.UserIdOf(User) ?? 0;
    private bool IsAdmin => User.IsInRole("Administrator") || User.FindFirst("role")?.Value == "Administrator";

    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await whatsNew.GetUnseenAsync(UserId, IsAdmin));

    // For the link from the version display: the latest entries whether seen or not.
    [HttpGet("history")]
    public IActionResult History([FromQuery] int limit = 20) => Ok(whatsNew.GetHistory(IsAdmin, limit));

    // Called when the window is closed. The server records the running version itself.
    [HttpPost("seen")]
    public async Task<IActionResult> MarkSeen()
    {
        await whatsNew.MarkSeenAsync(UserId);
        return NoContent();
    }
}
