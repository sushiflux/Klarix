using System.Security.Claims;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Klarix.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Klarix.Api.Localization;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/recurring-transactions")]
[Authorize]
public class RecurringTransactionsController(IDbContextFactory<AppDbContext> factory, RecurringSuggestionService suggestionSvc) : ApiControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // Automatisch erkannte, noch nicht als RecurringTransaction erfasste Muster aus dem echten
    // Bank-Verlauf (RecurringSuggestionService) — Gegenstück zum rein manuellen "Als wiederkehrend
    // markieren" unten. Wird separat abgefragt statt in GetAll() eingebettet, da die Erkennung
    // über die letzten 12 Monate scannt und teurer ist als das reine Auflisten.
    [HttpGet("suggestions")]
    public async Task<IActionResult> GetSuggestions()
    {
        var suggestions = await suggestionSvc.GetSuggestionsAsync(UserId);
        return Ok(suggestions);
    }

    [HttpPost("suggestions/dismiss")]
    public async Task<IActionResult> DismissSuggestion([FromBody] DismissSuggestionRequest req)
    {
        await suggestionSvc.DismissAsync(UserId, req.Pattern, req.Amount);
        return NoContent();
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        await using var db = await factory.CreateDbContextAsync();

        // Abgelaufene (EndDate überschritten) automatisch deaktivieren, statt das nur bei der
        // Anzeige zu verstecken — hält IsActive konsistent für jeden Aufrufer, kein separater
        // Hintergrund-Job nötig, da es hier nur um Sichtbarkeit im Kalender geht.
        var today = DateTime.UtcNow.Date;
        var expired = await db.RecurringTransactions
            .Where(rt => rt.UserId == UserId && rt.IsActive && rt.EndDate != null && rt.EndDate < today)
            .ToListAsync();
        if (expired.Count > 0)
        {
            foreach (var rt in expired) rt.IsActive = false;
            await db.SaveChangesAsync();
        }

        var recurring = (await db.RecurringTransactions
            .Where(rt => rt.UserId == UserId)
            .Include(rt => rt.Category)
            .Include(rt => rt.Account)
            .ToListAsync())
            // Sorted in memory: SQLite would sort text by bytes (see TextOrder).
            .OrderBy(rt => rt.Description, TextOrder.Comparer).ThenBy(rt => rt.Id).ToList();

        // Pro Monat der letzten 12 Monate den tatsächlichen Buchungstag ermitteln, statt immer
        // nur den festen DayOfMonth der Regel zu zeigen — z.B. wenn "Enddatum 20." bedeutet, dass
        // die Rate meist am 20. abgebucht wird, die Bank aber in einem konkreten Monat schon am
        // 18. abbucht, soll der Kalender genau diesen Monat auf den 18. anzeigen. Rein visuell:
        // DayOfMonth selbst bleibt unverändert, nur monthlyOverrides { "yyyy-MM": tag } wird
        // zusätzlich mitgeschickt, wo eine echte Buchung für diesen Monat gefunden wurde.
        var rangeFrom = DateTime.Now.AddMonths(-12).Date;
        var candidateTxns = await db.Transactions
            .Where(t => t.UserId == UserId && t.Date >= rangeFrom)
            .ToListAsync();

        var items = recurring.Select(rt =>
        {
            var monthlyOverrides = new Dictionary<string, int>();
            if (rt.DayOfMonth != null)
            {
                foreach (var group in candidateTxns.GroupBy(t => new { t.Date.Year, t.Date.Month }))
                {
                    // Priorität: 1) exakte SourceTransactionId, 2) SEPA-Referenzen (Mandatsreferenz/
                    // EREF/IBAN — verlässlicher als Betrag+Text, siehe TransactionMatching.MatchesRecurring),
                    // 3) Fuzzy-Fallback (im selben Helper enthalten, falls keine Referenz vorliegt).
                    Transaction? match = null;
                    if (rt.SourceTransactionId.HasValue)
                        match = group.FirstOrDefault(t => t.Id == rt.SourceTransactionId.Value);
                    match ??= group.FirstOrDefault(t => TransactionMatching.MatchesRecurring(t, rt));
                    if (match is not null && match.Date.Day != rt.DayOfMonth)
                        monthlyOverrides[$"{group.Key.Year:D4}-{group.Key.Month:D2}"] = match.Date.Day;
                }
            }

            return new
            {
                rt.Id, rt.Description, rt.Amount, rt.Type, rt.DayOfMonth, rt.EndDate, rt.IsActive, rt.CreatedAt,
                categoryName  = rt.Category?.Name,
                categoryColor = rt.Category?.Color,
                accountName   = rt.Account?.Name,
                rt.CategoryId, rt.AccountId,
                monthlyOverrides,
            };
        }).ToList();
        return Ok(items);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] RecurringTransactionRequest req)
    {
        await using var db = await factory.CreateDbContextAsync();

        // Account, category and source transaction must belong to the caller — otherwise the
        // SEPA fields below would be copied from someone else's transaction.
        if (await OwnershipGuard.CheckAsync(db, UserId,
                accountId: req.AccountId, categoryId: req.CategoryId, transactionId: req.SourceTransactionId) is { } refError)
            return Fail(refError);

        // SEPA-Referenzfelder von der Quelltransaktion übernehmen (nicht live nachgeladen) — bleiben
        // damit auch dann als Match-Signal nutzbar, wenn SourceTransactionId später auf null fällt
        // (z.B. gelöschte Quelltransaktion). Siehe TransactionMatching.MatchesRecurring.
        Transaction? source = req.SourceTransactionId.HasValue
            ? await db.Transactions.FirstOrDefaultAsync(t => t.Id == req.SourceTransactionId.Value && t.UserId == UserId)
            : null;

        var rt = new RecurringTransaction
        {
            UserId      = UserId,
            Description = req.Description.Trim(),
            Amount      = req.Amount,
            Type        = req.Type,
            CategoryId  = req.CategoryId,
            AccountId   = req.AccountId,
            DayOfMonth  = req.DayOfMonth,
            EndDate     = req.EndDate,
            IsActive    = true,
            CreatedAt   = DateTime.UtcNow,
            SourceTransactionId = req.SourceTransactionId,
            RecipientIban     = source?.RecipientIban,
            RecipientBic      = source?.RecipientBic,
            MandateReference  = source?.MandateReference,
            CreditorId        = source?.CreditorId,
            EndToEndReference = source?.EndToEndReference,
            CustomerReference = source?.CustomerReference,
        };
        db.RecurringTransactions.Add(rt);
        await db.SaveChangesAsync();
        return Ok(new { rt.Id });
    }

    [HttpPatch("{id:int}/toggle")]
    public async Task<IActionResult> Toggle(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var rt = await db.RecurringTransactions.FirstOrDefaultAsync(r => r.Id == id && r.UserId == UserId);
        if (rt is null) return NotFoundError(Messages.Finance.RecurringNotFound);
        rt.IsActive = !rt.IsActive;
        await db.SaveChangesAsync();
        return Ok(new { rt.IsActive });
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var rt = await db.RecurringTransactions.FirstOrDefaultAsync(r => r.Id == id && r.UserId == UserId);
        if (rt is null) return NotFoundError(Messages.Finance.RecurringNotFound);
        db.RecurringTransactions.Remove(rt);
        await db.SaveChangesAsync();
        return NoContent();
    }
}

public record RecurringTransactionRequest(
    [System.ComponentModel.DataAnnotations.StringLength(FieldRules.TextMaxLength, ErrorMessage = ModelMsg.MaxLen)] string  Description,
    decimal Amount,
    string  Type,
    int?    CategoryId,
    int?    AccountId,
    int?    DayOfMonth,
    DateTime? EndDate,
    int?    SourceTransactionId = null);

public record DismissSuggestionRequest(string Pattern, decimal Amount);
