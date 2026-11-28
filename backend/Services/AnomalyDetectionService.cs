using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

// Reine Statistik (Z-Score/Prozentvergleich), kein ML.NET — bei so wenigen Datenpunkten pro
// Kategorie (aktuell wenige Monate Historie) ist ein Standardabweichungs-Vergleich zuverlässiger
// als ein trainiertes Anomaly-Detection-Modell, das selbst genug Trainingsdaten bräuchte.
public record Anomaly(
    string Type, // "CategorySpike" | "SubscriptionPriceIncrease"
    string Title,
    string Description,
    decimal? OldAmount,
    decimal? NewAmount,
    int? CategoryId,
    DateTime DetectedAt,
    // Structured fields (wave 4) so the client can compose title and description in any language.
    // Title/Description stay as German fallback text.
    string Kind, // "category_spike_up" | "category_spike_down" | "subscription_price_increase"
    string? CategoryName,
    string? SubscriptionName,
    decimal? Percent,
    int? HistoryMonths,
    string? Period); // "yyyy-MM" of the month a category spike refers to

public class AnomalyDetectionService(IDbContextFactory<AppDbContext> factory)
{
    // 2 Standardabweichungen ist die übliche statistische Grenze für "auffällig".
    private const double ZScoreThreshold = 2.0;
    // Mindestens 4 Vormonate mit Ausgaben in dieser Kategorie nötig, sonst ist die
    // Standardabweichung nicht aussagekräftig genug (zu wenig Historie).
    private const int MinHistoryMonths = 4;
    // Ein Abo, das mehr als 10% teurer geworden ist, gilt als Preissteigerung.
    private const decimal SubscriptionIncreaseThreshold = 0.10m;

    public async Task<List<Anomaly>> DetectAsync(int userId)
    {
        var anomalies = new List<Anomaly>();
        anomalies.AddRange(await DetectCategorySpikesAsync(userId));
        anomalies.AddRange(await DetectSubscriptionIncreasesAsync(userId));
        return anomalies.OrderByDescending(a => a.DetectedAt).ToList();
    }

    private async Task<List<Anomaly>> DetectCategorySpikesAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();

        var now = DateTime.Now;
        var rangeFrom = new DateTime(now.Year, now.Month, 1).AddMonths(-12);

        var txns = await db.Transactions
            .Where(t => t.UserId == userId && t.Type == TransactionType.Expense && t.Date >= rangeFrom)
            // The parent is loaded too: a spike in a subcategory is reported under the top-level name.
            .Include(t => t.Category).ThenInclude(c => c!.ParentCategory)
            .ToListAsync();

        var currentMonthKey = (now.Year, now.Month);
        var results = new List<Anomaly>();

        // Nach effektiver Oberkategorie gruppieren — gleiches Rollup-Prinzip wie
        // DashboardService.GetCategorySpendingAsync (Unterkategorie zählt zur Oberkategorie).
        var byCategory = txns
            .Where(t => t.Category != null)
            .GroupBy(t => t.Category!.ParentCategoryId ?? t.Category!.Id);

        foreach (var catGroup in byCategory)
        {
            var monthSums = catGroup
                .GroupBy(t => (t.Date.Year, t.Date.Month))
                .ToDictionary(g => g.Key, g => g.Sum(t => t.Amount));

            if (!monthSums.TryGetValue(currentMonthKey, out var currentAmount)) continue;

            var history = monthSums.Where(kv => kv.Key != currentMonthKey).Select(kv => kv.Value).ToList();
            if (history.Count < MinHistoryMonths) continue;

            var mean = history.Average();
            var variance = history.Sum(x => Math.Pow((double)(x - mean), 2)) / history.Count;
            var stddev = Math.Sqrt(variance);
            if (stddev < 0.01) continue; // konstante Historie ohne jede Schwankung — kein Ausreißer bewertbar

            var zScore = ((double)currentAmount - (double)mean) / stddev;
            if (Math.Abs(zScore) < ZScoreThreshold) continue;

            var category = catGroup.First().Category!.ParentCategoryId != null
                ? catGroup.First().Category!.ParentCategory
                : catGroup.First().Category;
            var categoryName = category?.Name ?? catGroup.First().Category!.Name;
            var direction = zScore > 0 ? "höher" : "niedriger";

            results.Add(new Anomaly(
                "CategorySpike",
                $"Ungewöhnliche Ausgaben bei „{categoryName}“",
                $"Diesen Monat {fmtEuro(currentAmount)} in „{categoryName}“ — {direction} als der Durchschnitt der letzten {history.Count} Monate ({fmtEuro((decimal)mean)}).",
                (decimal)mean, currentAmount, catGroup.Key, now,
                zScore > 0 ? "category_spike_up" : "category_spike_down",
                categoryName, null,
                // Percent against the average; undefined when the average is 0.
                mean > 0 ? Math.Round((currentAmount - (decimal)mean) / (decimal)mean * 100m, 1) : null,
                history.Count,
                $"{now.Year:D4}-{now.Month:D2}"));
        }

        return results;
    }

    private async Task<List<Anomaly>> DetectSubscriptionIncreasesAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();

        var recurring = await db.RecurringTransactions
            .Where(rt => rt.UserId == userId && rt.IsActive)
            .Include(rt => rt.Category)
            .ToListAsync();
        if (recurring.Count == 0) return [];

        var rangeFrom = DateTime.Now.AddMonths(-3);
        var candidateTxns = await db.Transactions
            .Where(t => t.UserId == userId && t.Date >= rangeFrom)
            .OrderByDescending(t => t.Date)
            .ToListAsync();

        var results = new List<Anomaly>();
        foreach (var rt in recurring)
        {
            var match = rt.SourceTransactionId.HasValue
                ? candidateTxns.FirstOrDefault(t => t.Id == rt.SourceTransactionId.Value)
                : null;
            match ??= candidateTxns.FirstOrDefault(t => TransactionMatching.MatchesRecurring(t, rt));
            if (match is null) continue;

            if (rt.Amount <= 0) continue; // no meaningful percentage against a zero/negative expectation
            var increase = (match.Amount - rt.Amount) / rt.Amount;
            if (increase < SubscriptionIncreaseThreshold) continue;

            results.Add(new Anomaly(
                "SubscriptionPriceIncrease",
                $"„{rt.Description}“ ist teurer geworden",
                $"Zuletzt {fmtEuro(match.Amount)} abgebucht statt der erwarteten {fmtEuro(rt.Amount)} — eine Steigerung um {increase:P0}.",
                rt.Amount, match.Amount, rt.CategoryId, match.Date,
                "subscription_price_increase",
                rt.Category?.Name, rt.Description,
                Math.Round(increase * 100m, 1), null, null));
        }

        return results;
    }

    private static string fmtEuro(decimal amount) => amount.ToString("C", System.Globalization.CultureInfo.GetCultureInfo("de-DE"));
}
