using System.Security.Claims;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/lenders")]
[Authorize]
public class LendersController(IDbContextFactory<AppDbContext> factory) : ApiControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        await using var db = await factory.CreateDbContextAsync();
        return Ok(await db.Lenders
            .Where(l => l.UserId == UserId)
            .OrderBy(l => l.Name)
            .Select(l => new { l.Id, l.Name, l.Icon, l.Color })
            .ToListAsync());
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] Lender l)
    {
        if (string.IsNullOrWhiteSpace(l.Name)) return BadRequestError(ErrorCodes.ValidationFailed, "Der Name des Kreditgebers darf nicht leer sein.");
        if (l.Name.Length > FieldRules.NameMaxLength || (l.Icon?.Length ?? 0) > FieldRules.IconMaxLength || (l.Color?.Length ?? 0) > FieldRules.ColorMaxLength)
            return BadRequestError(ErrorCodes.ValidationFailed, $"Name höchstens {FieldRules.NameMaxLength}, Icon höchstens {FieldRules.IconMaxLength}, Farbe höchstens {FieldRules.ColorMaxLength} Zeichen.");
        // Over-posting guard: ids are assigned by the database.
        l.Id     = 0;
        l.UserId = UserId;
        l.User   = null;
        await using var db = await factory.CreateDbContextAsync();
        db.Lenders.Add(l);
        await db.SaveChangesAsync();
        return Ok(new { l.Id, l.Name, l.Icon, l.Color });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] Lender l)
    {
        if (string.IsNullOrWhiteSpace(l.Name)) return BadRequestError(ErrorCodes.ValidationFailed, "Der Name des Kreditgebers darf nicht leer sein.");
        await using var db = await factory.CreateDbContextAsync();
        var existing = await db.Lenders.FirstOrDefaultAsync(x => x.Id == id && x.UserId == UserId);
        if (existing is null) return NotFoundError("Kreditgeber nicht gefunden.");
        existing.Name  = l.Name.Trim();
        existing.Icon  = string.IsNullOrWhiteSpace(l.Icon)  ? "account_balance" : l.Icon.Trim();
        existing.Color = string.IsNullOrWhiteSpace(l.Color) ? "#0ea5e9"         : l.Color.Trim();
        await db.SaveChangesAsync();
        return Ok(new { existing.Id, existing.Name, existing.Icon, existing.Color });
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var existing = await db.Lenders.FirstOrDefaultAsync(x => x.Id == id && x.UserId == UserId);
        if (existing is null) return NotFoundError("Kreditgeber nicht gefunden.");
        db.Lenders.Remove(existing);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
