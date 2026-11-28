using System.Security.Claims;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/thresholds")]
[Authorize]
public class ThresholdsController(IDbContextFactory<AppDbContext> factory) : ApiControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        await using var db = await factory.CreateDbContextAsync();
        var list = await db.Thresholds
            .Where(t => t.UserId == UserId)
            .Select(t => new { t.Metric, t.Warn, t.Crit, t.Alias })
            .ToListAsync();
        return Ok(list);
    }

    [HttpPut("{metric}")]
    public async Task<IActionResult> Upsert(string metric, [FromBody] ThresholdInput input)
    {
        if (metric.Length > FieldRules.NameMaxLength || (input.Alias?.Length ?? 0) > FieldRules.NameMaxLength)
            return BadRequestError(ErrorCodes.ValidationFailed, $"Metrik und Alias dürfen höchstens {FieldRules.NameMaxLength} Zeichen lang sein.");
        if (input.Warn < 1 || input.Crit > 100 || input.Warn >= input.Crit)
            return BadRequestError(ErrorCodes.ThresholdInvalid, "Warnschwelle muss kleiner als die kritische Schwelle sein, beide zwischen 1 und 100.");

        await using var db = await factory.CreateDbContextAsync();
        var existing = await db.Thresholds
            .FirstOrDefaultAsync(t => t.UserId == UserId && t.Metric == metric);

        if (existing is null)
        {
            db.Thresholds.Add(new Threshold { UserId = UserId, Metric = metric, Warn = input.Warn, Crit = input.Crit, Alias = input.Alias });
        }
        else
        {
            existing.Warn  = input.Warn;
            existing.Crit  = input.Crit;
            existing.Alias = input.Alias;
        }

        await db.SaveChangesAsync();
        return Ok(new { metric, input.Warn, input.Crit, input.Alias });
    }
}

public record ThresholdInput(int Warn, int Crit, string? Alias);
