using System.Security.Claims;
using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Klarix.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Klarix.Api.Localization;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/goals")]
[Authorize]
[RequireFeature(AppSettingsService.Keys.FeatureGoals)]
public class GoalsController(GoalService svc, ActivityLogService log) : ApiControllerBase
{
    private int    UserId   => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string UserName => User.FindFirst("name")?.Value ?? "";

    // accountId (optional): the goals of that account plus the goals without an account; without it all goals.
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] int? accountId = null) =>
        Ok(await svc.GetAllAsync(UserId, accountId));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] GoalInput input)
    {
        var invalid = FinanceInputValidation.Goal(input);
        if (input.AccountId is { } accountId && !await svc.OwnsAccountAsync(UserId, accountId))
            FinanceInputValidation.AccountNotOwned(invalid, accountId);
        if (!invalid.IsEmpty) return ValidationFailed(invalid);
        var result = await svc.CreateAsync(UserId, input);
        await log.LogAsync(UserId, UserName, LogActions.GoalCreated, LogCategories.Data);
        return Ok(result);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(int id, [FromBody] GoalInput input)
    {
        var invalid = FinanceInputValidation.Goal(input);
        if (input.AccountId is { } accountId && !await svc.OwnsAccountAsync(UserId, accountId))
            FinanceInputValidation.AccountNotOwned(invalid, accountId);
        if (!invalid.IsEmpty) return ValidationFailed(invalid);
        var result = await svc.UpdateAsync(UserId, id, input);
        if (result is null) return NotFoundError(Messages.Finance.GoalNotFound);
        await log.LogAsync(UserId, UserName, LogActions.GoalUpdated, LogCategories.Data);
        return Ok(result);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        var ok = await svc.DeleteAsync(UserId, id);
        if (!ok) return NotFoundError(Messages.Finance.GoalNotFound);
        await log.LogAsync(UserId, UserName, LogActions.GoalDeleted, LogCategories.Data);
        return NoContent();
    }

    [HttpPost("{id}/deposit")]
    public async Task<IActionResult> Deposit(int id, [FromBody] DepositRequest req)
    {
        var invalid = FinanceInputValidation.PositiveAmount(req.Amount);
        if (!invalid.IsEmpty) return ValidationFailed(invalid);
        var result = await svc.DepositAsync(UserId, id, req.Amount);
        return result is null ? NotFoundError(Messages.Finance.GoalNotFound) : Ok(result);
    }
}

public record DepositRequest(decimal Amount);
