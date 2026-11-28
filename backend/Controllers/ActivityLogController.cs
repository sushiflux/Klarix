using Klarix.Api.Security;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Klarix.Api.Controllers;

// Read-only view of the audit trail. Administrators only; there is no endpoint that changes or
// removes entries.
[ApiController]
[Route("api/activity-log")]
[Authorize(Policy = Policies.AdminOnly)]
public class ActivityLogController(ActivityLogService logService) : ApiControllerBase
{
    private const int MaxPageSize = 200;

    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] int    page     = 1,
        [FromQuery] int    pageSize = 50,
        [FromQuery] string? category = null,
        [FromQuery] string? action   = null,
        [FromQuery] int?    userId   = null)
    {
        page     = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var (items, total) = await logService.GetPagedAsync(page, pageSize, category, action, userId);
        return Ok(new { items, total, page, pageSize });
    }

    [HttpGet("actions")]
    public async Task<IActionResult> GetActions([FromQuery] string? category = null) =>
        Ok(await logService.GetActionsAsync(category));
}
