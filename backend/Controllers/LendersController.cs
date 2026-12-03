using System.Security.Claims;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Klarix.Api.Localization;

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
        var lenders = await db.Lenders
            .Where(l => l.UserId == UserId)
            .Select(l => new { l.Id, l.Name, l.Icon, l.Color })
            .ToListAsync();
        // Sorted in memory: SQLite would sort names by bytes (see TextOrder).
        return Ok(lenders.OrderBy(l => l.Name, TextOrder.Comparer).ThenBy(l => l.Id).ToList());
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] Lender l)
    {
        if (string.IsNullOrWhiteSpace(l.Name)) return BadRequestError(ErrorCodes.ValidationFailed, Messages.Finance.LenderNameEmpty);
        if (l.Name.Length > FieldRules.NameMaxLength || (l.Icon?.Length ?? 0) > FieldRules.IconMaxLength || (l.Color?.Length ?? 0) > FieldRules.ColorMaxLength)
            return BadRequestError(ErrorCodes.ValidationFailed, Messages.Finance.NameIconColorLimits.With(FieldRules.NameMaxLength, FieldRules.IconMaxLength, FieldRules.ColorMaxLength));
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
        if (string.IsNullOrWhiteSpace(l.Name)) return BadRequestError(ErrorCodes.ValidationFailed, Messages.Finance.LenderNameEmpty);
        await using var db = await factory.CreateDbContextAsync();
        var existing = await db.Lenders.FirstOrDefaultAsync(x => x.Id == id && x.UserId == UserId);
        if (existing is null) return NotFoundError(Messages.Finance.LenderNotFound);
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
        if (existing is null) return NotFoundError(Messages.Finance.LenderNotFound);
        db.Lenders.Remove(existing);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
