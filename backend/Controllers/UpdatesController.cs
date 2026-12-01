using Klarix.Api.Security;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Klarix.Api.Controllers;

// Update check for administrators: is a newer build of the chosen channel published? This is the
// notice only; the update itself is run by the platform (Unraid, docker compose, installer).
[ApiController]
[Route("api/updates")]
[Authorize(Policy = Policies.AdminOnly)]
public class UpdatesController(UpdateCheckService updates) : ApiControllerBase
{
    // State of the last check (kept on the server, so every window shows the same).
    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await updates.GetStatusAsync(Language));

    // "Nach Updates suchen": asks the release source now.
    [HttpPost("check")]
    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    public async Task<IActionResult> Check() => Ok(await updates.CheckAsync(force: true, Language));
}
