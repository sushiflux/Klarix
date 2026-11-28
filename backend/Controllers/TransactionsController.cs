using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Klarix.Api.Data.Models;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/transactions")]
[Authorize]
public class TransactionsController(TransactionService svc, ActivityLogService log) : ApiControllerBase
{
    private int    UserId   => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string UserName => User.FindFirst("name")?.Value ?? "";

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var items = await svc.GetAllWithSuggestionsAsync(UserId);
        return Ok(items.Select(x => ProjectWithSuggestion(x.Transaction, x.SuggestedCategory)));
    }

    // Für den Klick auf die Einnahmen/Ausgaben-Kachel im Dashboard — alle Transaktionen eines Typs
    // (Income/Expense) im selben Zeitraum-Filter (Presets oder individuelles Datum), den auch die
    // Analysen-Karte verwendet. Gleiche from/to-vs-months-Semantik wie GET /api/dashboard.
    [HttpGet("by-type")]
    public async Task<IActionResult> GetByType(
        [FromQuery] TransactionType type, [FromQuery] int? accountId = null, [FromQuery] int months = 6,
        [FromQuery] DateTime? from = null, [FromQuery] DateTime? to = null)
    {
        var txns = await svc.GetByTypeAndRangeAsync(UserId, type, accountId, months, from, to);
        return Ok(txns.Select(t => ProjectWithSuggestion(t, null)));
    }

    // Category/Account werden hier bewusst NEU als eigene anonyme Objekte projiziert statt die von
    // EF getrackten Entity-Instanzen direkt zu serialisieren: dieselbe Category-Instanz (z.B.
    // "Keine Kategorie") ist im selben DbContext für viele Transaktionen identisch, und
    // System.Text.Json's ReferenceHandler.IgnoreCycles erkennt jede mehrfach referenzierte
    // Objektinstanz per Referenzgleichheit als potenziellen Zyklus — nicht nur echte Zyklen — und
    // serialisiert sie ab dem zweiten Auftreten als null. Ergebnis war, dass praktisch jede
    // Transaktion außer der ersten pro Kategorie plötzlich "Keine Kategorie" zeigte.
    private static object ProjectWithSuggestion(Transaction t, Category? suggestedCategory) => new
    {
        t.Id, t.UserId, t.Amount, t.Description,
        t.Date, t.CategoryId, t.AccountId, t.DebtId,
        Type = t.Type.ToString(), t.Notes,
        t.IsBankSynced, t.IsPending,
        // SEPA-Referenzfelder — nur für die Detailansicht im Frontend (Popup bei Klick/Kontextmenü
        // auf eine Transaktion), nicht Teil des Matchings hier (das läuft rein backend-intern über
        // TransactionMatching.MatchesRecurring).
        t.RecipientIban, t.RecipientBic, t.MandateReference, t.CreditorId, t.EndToEndReference, t.CustomerReference,
        Category = t.Category is null ? null : new
        {
            t.Category.Id, t.Category.Name, t.Category.Color, t.Category.Icon, t.Category.IsDefault,
            t.Category.ParentCategoryId,
            ParentCategory = t.Category.ParentCategory is null ? null : new
            {
                t.Category.ParentCategory.Id, t.Category.ParentCategory.Name, t.Category.ParentCategory.Color,
            },
        },
        Account = t.Account is null ? null : new
        {
            t.Account.Id, t.Account.Name, t.Account.Type, t.Account.Color, t.Account.IsDefault, t.Account.CurrentBalance,
        },
        SuggestedCategoryId    = suggestedCategory?.Id,
        SuggestedCategoryName  = suggestedCategory?.Name,
        SuggestedCategoryColor = suggestedCategory?.Color,
    };

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] Transaction tx)
    {
        tx.Id     = id;
        tx.UserId = UserId;
        // Navigation objects from the body are never applied (over-posting guard).
        tx.Category = null;
        tx.Account  = null;
        tx.Debt     = null;
        tx.User     = null;
        var (result, error) = await svc.UpdateAsync(tx);
        if (error is not null) return Fail(error);
        if (result is null) return NotFoundError($"Transaktion {id} nicht gefunden.");
        await log.LogAsync(UserId, UserName, LogActions.TransactionUpdated, LogCategories.Data);
        return Ok(result);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var (found, locked) = await svc.DeleteAsync(id, UserId);
        if (!found) return NotFoundError($"Transaktion {id} nicht gefunden.");
        if (locked) return Fail(StatusCodes.Status409Conflict, ErrorCodes.TransactionLocked,
            "Transaktionen auf FinTS-verknüpften Konten können nicht gelöscht werden.");
        await log.LogAsync(UserId, UserName, LogActions.TransactionDeleted, LogCategories.Data);
        return NoContent();
    }

    [HttpDelete("bulk")]
    public async Task<IActionResult> BulkDelete([FromBody] BulkIdsRequest req)
    {
        var count = await svc.BulkDeleteAsync(req.Ids, UserId);
        await log.LogAsync(UserId, UserName, LogActions.TransactionsBulkDeleted, LogCategories.Data);
        return Ok(new { deleted = count });
    }

    [HttpDelete("all")]
    public async Task<IActionResult> DeleteAll()
    {
        var count = await svc.DeleteAllAsync(UserId);
        await log.LogAsync(UserId, UserName, LogActions.TransactionsBulkDeleted, LogCategories.Data);
        return Ok(new { deleted = count });
    }

    [HttpPatch("bulk-category")]
    public async Task<IActionResult> BulkCategory([FromBody] BulkCategoryRequest req)
    {
        var (count, error) = await svc.BulkUpdateCategoryAsync(req.Ids, req.CategoryId, UserId);
        if (error is not null) return Fail(error);
        return Ok(new { updated = count });
    }
}

public record BulkIdsRequest(
    [MaxLength(FieldRules.MaxIdsPerRequest, ErrorMessage = "Höchstens {1} Einträge pro Anfrage.")] List<int> Ids);
public record BulkCategoryRequest(
    [MaxLength(FieldRules.MaxIdsPerRequest, ErrorMessage = "Höchstens {1} Einträge pro Anfrage.")] List<int> Ids,
    int? CategoryId);
