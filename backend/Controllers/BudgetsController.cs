using System.Security.Claims;
using Klarix.Api.Data.Models;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/budgets")]
[Authorize]
[RequireFeature(AppSettingsService.Keys.FeatureBudgets, "Budget-Planer")]
public class BudgetsController(BudgetService svc, ActivityLogService log) : ApiControllerBase
{
    private int    UserId   => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string UserName => User.FindFirst("name")?.Value ?? "";

    // accountId (optional): the actual spending counts only the bookings of that account. The planned amounts belong to the
    // category and stay the same, and an id of someone else's account simply matches no booking of the caller.
    [HttpGet]
    public async Task<IActionResult> GetByMonth([FromQuery] int month, [FromQuery] int year, [FromQuery] int? accountId = null)
    {
        var budgets  = await svc.GetByMonthAsync(UserId, month, year);
        var spending = await svc.GetActualSpendingAsync(UserId, month, year, accountId);
        var result   = budgets.Select(b => new
        {
            b.Id, b.CategoryId, b.PlannedAmount, b.Month, b.Year,
            Category = b.Category is null ? null : new { b.Category.Id, b.Category.Name, b.Category.Color, b.Category.Icon },
            Actual   = spending.GetValueOrDefault(b.CategoryId)
        });
        return Ok(result);
    }

    [HttpPut]
    public async Task<IActionResult> Upsert([FromBody] Budget budget)
    {
        var invalid = FinanceInputValidation.Budget(budget.PlannedAmount);
        if (!invalid.IsEmpty) return ValidationFailed(invalid);
        // Over-posting guard: the row is matched by (user, category, month, year), never by an
        // id or navigation object from the body.
        budget.Id       = 0;
        budget.UserId   = UserId;
        budget.User     = null;
        budget.Category = null;
        var error = await svc.UpsertAsync(budget);
        if (error is not null) return Fail(error);
        await log.LogAsync(UserId, UserName, LogActions.BudgetUpdated, LogCategories.Data);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await svc.DeleteAsync(UserId, id);
        await log.LogAsync(UserId, UserName, LogActions.BudgetDeleted, LogCategories.Data);
        return NoContent();
    }
}
