using System.Security.Claims;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/anomalies")]
[Authorize]
public class AnomaliesController(AnomalyDetectionService svc) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> GetAll() =>
        Ok(await svc.DetectAsync(UserId));
}
