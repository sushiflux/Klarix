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
[Route("api/payment-methods")]
[Authorize]
public class PaymentMethodsController(IDbContextFactory<AppDbContext> factory) : ApiControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        await using var db = await factory.CreateDbContextAsync();
        var methods = await db.PaymentMethods
            .Where(p => p.UserId == UserId)
            .Select(p => new { p.Id, p.Name, p.Icon, p.Color })
            .ToListAsync();
        // Sorted in memory: SQLite would sort names by bytes (see TextOrder).
        return Ok(methods.OrderBy(p => p.Name, TextOrder.Comparer).ThenBy(p => p.Id).ToList());
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] PaymentMethod p)
    {
        if (string.IsNullOrWhiteSpace(p.Name)) return BadRequestError(ErrorCodes.ValidationFailed, Messages.Finance.PaymentMethodNameEmpty);
        if (p.Name.Length > FieldRules.NameMaxLength || (p.Icon?.Length ?? 0) > FieldRules.IconMaxLength || (p.Color?.Length ?? 0) > FieldRules.ColorMaxLength)
            return BadRequestError(ErrorCodes.ValidationFailed, Messages.Finance.NameIconColorLimits.With(FieldRules.NameMaxLength, FieldRules.IconMaxLength, FieldRules.ColorMaxLength));
        // Over-posting guard: ids are assigned by the database.
        p.Id     = 0;
        p.UserId = UserId;
        p.User   = null;
        await using var db = await factory.CreateDbContextAsync();
        db.PaymentMethods.Add(p);
        await db.SaveChangesAsync();
        return Ok(new { p.Id, p.Name, p.Icon, p.Color });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] PaymentMethod p)
    {
        if (string.IsNullOrWhiteSpace(p.Name)) return BadRequestError(ErrorCodes.ValidationFailed, Messages.Finance.PaymentMethodNameEmpty);
        await using var db = await factory.CreateDbContextAsync();
        var existing = await db.PaymentMethods.FirstOrDefaultAsync(x => x.Id == id && x.UserId == UserId);
        if (existing is null) return NotFoundError(Messages.Finance.PaymentMethodNotFound);
        existing.Name  = p.Name.Trim();
        existing.Icon  = string.IsNullOrWhiteSpace(p.Icon)  ? "credit_card" : p.Icon.Trim();
        existing.Color = string.IsNullOrWhiteSpace(p.Color) ? "#6366f1"     : p.Color.Trim();
        await db.SaveChangesAsync();
        return Ok(new { existing.Id, existing.Name, existing.Icon, existing.Color });
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var existing = await db.PaymentMethods.FirstOrDefaultAsync(x => x.Id == id && x.UserId == UserId);
        if (existing is null) return NotFoundError(Messages.Finance.PaymentMethodNotFound);
        db.PaymentMethods.Remove(existing);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
