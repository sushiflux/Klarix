using System.Security.Claims;
using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Klarix.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/debts")]
[Authorize]
public class DebtsController(DebtService svc, ActivityLogService log) : ApiControllerBase
{
    private int    UserId   => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string UserName => User.FindFirst("name")?.Value ?? "";

    [HttpGet]
    // accountId (optional): the loans of that account plus the loans without an account; without it all loans.
    public async Task<IActionResult> GetAll([FromQuery] int? accountId = null) =>
        Ok(await svc.GetAllAsync(UserId, accountId));

    [HttpPost]
    [RequireFeature(AppSettingsService.Keys.FeatureDebts, "Kredite & Schulden")]
    public async Task<IActionResult> Create([FromBody] DebtInput input)
    {
        var invalid = FinanceInputValidation.Debt(input);
        if (input.AccountId is { } accountId && !await svc.OwnsAccountAsync(UserId, accountId))
            FinanceInputValidation.AccountNotOwned(invalid, accountId);
        if (!invalid.IsEmpty) return ValidationFailed(invalid);
        var (result, error) = await svc.CreateAsync(UserId, input);
        if (error is not null) return Fail(error);
        await log.LogAsync(UserId, UserName, LogActions.DebtCreated, LogCategories.Data);
        return Ok(result);
    }

    [HttpPut("{id}")]
    [RequireFeature(AppSettingsService.Keys.FeatureDebts, "Kredite & Schulden")]
    public async Task<IActionResult> Update(int id, [FromBody] DebtInput input)
    {
        var invalid = FinanceInputValidation.Debt(input);
        if (input.AccountId is { } accountId && !await svc.OwnsAccountAsync(UserId, accountId))
            FinanceInputValidation.AccountNotOwned(invalid, accountId);
        if (!invalid.IsEmpty) return ValidationFailed(invalid);
        var (result, error) = await svc.UpdateAsync(UserId, id, input);
        if (error is not null) return Fail(error);
        if (result is null) return NotFoundError("Kredit nicht gefunden.");
        await log.LogAsync(UserId, UserName, LogActions.DebtUpdated, LogCategories.Data);
        return Ok(result);
    }

    [HttpDelete("{id}")]
    [RequireFeature(AppSettingsService.Keys.FeatureDebts, "Kredite & Schulden")]
    public async Task<IActionResult> Delete(int id)
    {
        var ok = await svc.DeleteAsync(UserId, id);
        if (!ok) return NotFoundError("Kredit nicht gefunden.");
        await log.LogAsync(UserId, UserName, LogActions.DebtDeleted, LogCategories.Data);
        return NoContent();
    }

    [HttpPost("{id}/pay")]
    [RequireFeature(AppSettingsService.Keys.FeatureDebts, "Kredite & Schulden")]
    public async Task<IActionResult> Pay(int id, [FromBody] PayRequest req)
    {
        var invalid = FinanceInputValidation.PositiveAmount(req.Amount);
        if (!invalid.IsEmpty) return ValidationFailed(invalid);
        var result = await svc.PayAsync(UserId, id, req.Amount, req.IsSonderzahlung);
        return result is null ? NotFoundError("Kredit nicht gefunden.") : Ok(result);
    }
}

public record PayRequest(decimal Amount, bool IsSonderzahlung);
