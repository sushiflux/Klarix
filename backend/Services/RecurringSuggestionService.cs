using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public record RecurringSuggestion(
    string    Pattern,
    string    Description,
    decimal   Amount,
    string    Type,
    int?      CategoryId,
    string?   CategoryName,
    string?   CategoryColor,
    int?      AccountId,
    int       Occurrences,
    int       SuggestedDayOfMonth,
    DateTime  LastDate);

// Erkennt wiederkehrende Ausgaben/Einnahmen aus dem echten Bank-Transaktionsverlauf, ohne dass
// der Nutzer selbst danach suchen muss — Gegenstück zum manuellen "Als wiederkehrend markieren"
// in Transactions.tsx. Ein Muster gilt als Kandidat, wenn dieselbe (normalisierte) Beschreibung
// mit demselben (toleranten) Betrag in mindestens 3 verschiedenen Kalendermonaten mit ungefähr
// monatlichem Abstand auftaucht — bewusst kein starres "Tag X jeden Monat", da echte Buchungen
// (Miete, Abos) um ein paar Tage schwanken können (Wochenenden, Feiertage).
public class RecurringSuggestionService(IDbContextFactory<AppDbContext> factory)
{
    private const int    MinOccurrences   = 3;
    // 2% tolerance for slightly varying amounts (e.g. utility instalments). Decimal on purpose: amounts are decimal, and
    // since .NET 11 a double -> decimal cast keeps the binary error of 0.02 (0.0200000000000000004163...).
    private const decimal AmountTolerance = 0.02m;
    private const int    MinIntervalDays  = 21;
    private const int    MaxIntervalDays  = 40;

    public async Task<List<RecurringSuggestion>> GetSuggestionsAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();

        var cutoff = DateTime.Now.AddMonths(-12);
        var txns = await db.Transactions
            .Include(t => t.Category)
            .Where(t => t.UserId == userId && t.Date >= cutoff && !t.IsPending)
            .OrderBy(t => t.Date)
            .ToListAsync();

        var existingRecurring = await db.RecurringTransactions
            .Where(rt => rt.UserId == userId && rt.IsActive)
            .Select(rt => new { rt.Description, rt.Amount })
            .ToListAsync();

        var dismissed = await db.DismissedRecurringSuggestions
            .Where(d => d.UserId == userId)
            .Select(d => new { d.Pattern, d.Amount })
            .ToListAsync();

        // Grobe Gruppierung nach Muster + auf ganze Euro gerundetem Betrag — die Fein-Prüfung
        // (echte Betragstoleranz, Abstand) läuft danach innerhalb jeder Gruppe.
        var groups = txns
            .Where(t => !string.IsNullOrEmpty(TransactionMatching.NormalizePattern(t.Description)))
            .GroupBy(t => (Pattern: TransactionMatching.NormalizePattern(t.Description), RoundedAmount: Math.Round(t.Amount)));

        var suggestions = new List<RecurringSuggestion>();

        foreach (var group in groups)
        {
            var candidates = group.OrderBy(t => t.Date).ToList();
            if (candidates.Count < MinOccurrences) continue;

            // Innerhalb der groben Gruppe nach echter Betragstoleranz clustern (z.B. 49,99€ und
            // 9,99€ landen sonst durch das Runden in derselben Gruppe, falls RoundedAmount
            // zufällig kollidiert — sehr unwahrscheinlich, aber die Feinprüfung fängt es ab).
            var used = new bool[candidates.Count];
            for (var i = 0; i < candidates.Count; i++)
            {
                if (used[i]) continue;
                var cluster = new List<Transaction> { candidates[i] };
                used[i] = true;
                for (var j = i + 1; j < candidates.Count; j++)
                {
                    if (used[j]) continue;
                    var diff = Math.Abs(candidates[j].Amount - candidates[i].Amount);
                    if (diff <= candidates[i].Amount * AmountTolerance)
                    {
                        cluster.Add(candidates[j]);
                        used[j] = true;
                    }
                }

                if (cluster.Count < MinOccurrences) continue;

                // Monatlicher Abstand: aufeinanderfolgende Buchungen müssen im Schnitt 21-40 Tage
                // auseinanderliegen (deckt Kalendermonat-Schwankungen inkl. Wochenend-/Feiertags-
                // verschiebung ab) — verhindert, dass z.B. 3 zufällige Amazon-Bestellungen in
                // derselben Woche als "wiederkehrend" durchgehen.
                var distinctMonths = cluster.Select(t => (t.Date.Year, t.Date.Month)).Distinct().Count();
                if (distinctMonths < MinOccurrences) continue;

                var intervals = new List<double>();
                for (var k = 1; k < cluster.Count; k++)
                    intervals.Add((cluster[k].Date - cluster[k - 1].Date).TotalDays);
                var avgInterval = intervals.Count > 0 ? intervals.Average() : 0;
                if (avgInterval < MinIntervalDays || avgInterval > MaxIntervalDays) continue;

                var pattern = group.Key.Pattern;
                var last    = cluster[^1];
                var avgAmount = cluster.Average(t => t.Amount);

                // Bereits als RecurringTransaction erfasst oder vom Nutzer explizit abgelehnt?
                var alreadyRecurring = existingRecurring.Any(rt =>
                    TransactionMatching.NormalizePattern(rt.Description) == pattern &&
                    Math.Abs(rt.Amount - avgAmount) <= avgAmount * AmountTolerance);
                if (alreadyRecurring) continue;

                var isDismissed = dismissed.Any(d =>
                    d.Pattern == pattern &&
                    Math.Abs(d.Amount - avgAmount) <= avgAmount * AmountTolerance);
                if (isDismissed) continue;

                suggestions.Add(new RecurringSuggestion(
                    Pattern:             pattern,
                    Description:         last.Description,
                    Amount:              Math.Round(avgAmount, 2),
                    Type:                last.Type.ToString(),
                    CategoryId:          last.CategoryId,
                    CategoryName:        last.Category?.Name,
                    CategoryColor:       last.Category?.Color,
                    AccountId:           last.AccountId,
                    Occurrences:         cluster.Count,
                    SuggestedDayOfMonth: last.Date.Day,
                    LastDate:            last.Date));
            }
        }

        return suggestions.OrderByDescending(s => s.Occurrences).ThenByDescending(s => s.LastDate).ToList();
    }

    public async Task DismissAsync(int userId, string pattern, decimal amount)
    {
        await using var db = await factory.CreateDbContextAsync();
        // |d.Amount - amount| <= amount * tolerance, written as two comparisons: SQLite cannot translate Math.Abs on a decimal.
        // Same meaning for a negative amount: then low > high and nothing matches, as before (no absolute value is <= a
        // negative number).
        var tolerance = amount * AmountTolerance;
        var low = amount - tolerance;
        var high = amount + tolerance;
        var exists = await db.DismissedRecurringSuggestions
            .AnyAsync(d => d.UserId == userId && d.Pattern == pattern && d.Amount >= low && d.Amount <= high);
        if (exists) return;

        db.DismissedRecurringSuggestions.Add(new DismissedRecurringSuggestion
        {
            UserId    = userId,
            Pattern   = pattern,
            Amount    = amount,
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
    }
}
