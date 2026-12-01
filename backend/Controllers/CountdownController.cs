using System.Security.Claims;
using Klarix.Api.Data;
using Klarix.Api.Dtos;
using Klarix.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Klarix.Api.Localization;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/countdown")]
[Authorize]
public class CountdownController(IDbContextFactory<AppDbContext> factory) : ApiControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(UserId);
        if (user is null) return NotFoundError(Messages.Auth.AccountGone);
        return Ok(new CountdownDto(user.CountdownEnabled, user.CountdownItemsJson));
    }
}
