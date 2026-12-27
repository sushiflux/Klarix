using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
[Authorize]
public class DashboardController(DashboardService svc) : ControllerBase
{
    // The answer holds one value per month and series, so the number of months has a limit (the app asks for 12 at most).
    // frontend/src/api/dashboardLayout.ts ignores a stored period outside the same limits.
    private const int MaxMonths = 120;

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] int? accountId = null,
        [FromQuery, Range(1, MaxMonths)] int months = 6, [FromQuery, Range(1, MaxMonths)] int catMonths = 6,
        [FromQuery] DateTime? from = null, [FromQuery] DateTime? to = null)
    {
        var now      = DateTime.Now;
        var balance  = await svc.GetTotalBalanceAsync(UserId, accountId);
        var month    = await svc.GetCurrentMonthTotalsAsync(UserId, accountId);
        var ytd      = await svc.GetYearToDateTotalsAsync(UserId, accountId);
        var spending = await svc.GetCategorySpendingAsync(UserId, catMonths, accountId, from, to);
        var trend    = await svc.GetMonthTrendAsync(UserId, months, accountId, from, to);
        var recent   = await svc.GetRecentTransactionsAsync(UserId, 5, accountId);
        var forecast = await svc.GetRecurringForecastAsync(UserId, accountId);
        var budgets = accountId == null
            ? await svc.GetBudgetProgressAsync(UserId, now.Month, now.Year)
            : [];

        return Ok(new
        {
            balance,
            income   = month.Income,
            expenses = month.Expenses,
            incomeYtd   = ytd.Income,
            expensesYtd = ytd.Expenses,
            recurringForecast = forecast,
            categorySpending = spending.Categories.Select(c => new
            {
                c.Id, c.Name, c.Color, c.Amount,
                Children = c.Children.Select(ch => new { ch.Id, ch.Name, ch.Color, ch.Amount })
            }),
            categoryTrend = spending.Trend,
            trend    = trend.Select(t => new { t.Label, t.Income, t.Expenses }),
            recentTransactions = recent.Select(t => new
            {
                t.Id, t.Description, t.Amount, t.Date, t.Notes,
                Type     = t.Type.ToString(),
                Category = t.Category is null ? null : new { t.Category.Name, t.Category.Color, t.Category.Icon }
            }),
            budgetProgress = budgets.Select(b => new
            {
                CategoryName  = b.BudgetPlan.Category?.Name ?? "",
                CategoryColor = b.BudgetPlan.Category?.Color ?? "#51c273",
                Planned       = b.BudgetPlan.PlannedAmount,
                b.Actual,
                Children = b.ChildBreakdown.Select(ch => new { ch.Id, ch.Name, ch.Color, ch.Amount })
            })
        });
    }

    // Das Dashboard hat kein anpassbares Kachel-Layout mehr (kein react-grid-layout) — nur noch
    // die Einstellungen, die der Nutzer über die Kachel-Steuerelemente selbst ändern kann
    // (Analysen-Zeitraum, Chart-Darstellung je Chart-Teil). Wird weiterhin in
    // ApplicationUser.DashboardLayoutJson gespeichert (kein Schema-Wechsel nötig), enthält aber
    // nur noch dieses kleine Objekt statt des früheren vollständigen Grid-Layouts.
    // The settings object is stored and returned as sent. The server deliberately does not know the chart
    // variant names (trendVariant, catVariant): the frontend ignores values it does not know.
    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings()
    {
        var json = await svc.GetDashboardLayoutAsync(UserId);
        if (string.IsNullOrEmpty(json)) return Ok(null);
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            return Content(json, "application/json");
        }
        catch
        {
            return Ok(null);
        }
    }

    [HttpPut("settings")]
    public async Task<IActionResult> UpdateSettings([FromBody] System.Text.Json.JsonElement settings)
    {
        await svc.UpdateDashboardLayoutAsync(UserId, settings.GetRawText());
        return NoContent();
    }
}
