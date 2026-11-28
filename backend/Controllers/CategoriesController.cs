using System.Security.Claims;
using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Klarix.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/categories")]
[Authorize]
public class CategoriesController(CategoryService svc, ActivityLogService log) : ApiControllerBase
{
    private int    UserId   => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string UserName => User.FindFirst("name")?.Value ?? "";

    [HttpGet]
    public async Task<IActionResult> GetAll() =>
        Ok(await svc.GetAllAsync(UserId));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] Category cat)
    {
        // Over-posting guard: ids are assigned by the database; default categories are only
        // created by the seeder.
        cat.Id        = 0;
        cat.UserId    = UserId;
        cat.IsDefault = false;
        var (result, error) = await svc.CreateAsync(cat);
        if (error is not null) return BadRequestError(ErrorCodes.CategoryRule, error!);
        await log.LogAsync(UserId, UserName, LogActions.CategoryCreated, LogCategories.Data);
        return Ok(result);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] Category cat)
    {
        cat.Id     = id;
        cat.UserId = UserId;
        var (result, error) = await svc.UpdateAsync(cat);
        if (error is not null) return BadRequestError(ErrorCodes.CategoryRule, error!);
        if (result is null) return NotFoundError("Kategorie nicht gefunden oder nicht änderbar (Standardkategorien sind fest).");
        await log.LogAsync(UserId, UserName, LogActions.CategoryUpdated, LogCategories.Data);
        return Ok(result);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var (found, locked, error) = await svc.DeleteAsync(id, UserId);
        if (!found) return NotFoundError("Kategorie nicht gefunden oder nicht änderbar (Standardkategorien sind fest).");
        if (locked) return BadRequestError(ErrorCodes.CategoryRule, error!);
        await log.LogAsync(UserId, UserName, LogActions.CategoryDeleted, LogCategories.Data);
        return NoContent();
    }
}
