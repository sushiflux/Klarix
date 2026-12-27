using System.Text.Json.Serialization;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public record MonthlyTrend(string Label, decimal Income, decimal Expenses);
public record CategorySpendingChild(int Id, string Name, string Color, decimal Amount);
public record CategorySpending(int Id, string Name, string Color, decimal Amount, List<CategorySpendingChild> Children);
// One category over time. Every booking counts under the category it is booked on, never under the main category.
// ParentId and ParentName are written as null for a main category (the app otherwise leaves null fields out).
public record CategoryTrendSeries(
    int Id, string Name, string Color,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? ParentId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? ParentName,
    decimal[] Amounts);
public record CategoryTrend(List<string> Labels, List<CategoryTrendSeries> Series);
// Totals per main category and the same bookings over time, both built from one list so their sums cannot differ.
public record CategorySpendingResult(List<CategorySpending> Categories, CategoryTrend Trend);
public record MonthlyTotals(decimal Income, decimal Expenses);
public record BudgetStatus(Budget BudgetPlan, decimal Actual, List<CategorySpendingChild> ChildBreakdown);

public class DashboardService(IDbContextFactory<AppDbContext> factory, TimeProvider? clock = null)
{
    // Local time, like DateTime.Now. Injectable so that tests can pin month ends and the change of year
    // for the two time series.
    private DateTime Now => (clock ?? TimeProvider.System).GetLocalNow().DateTime;

    public async Task<decimal> GetTotalBalanceAsync(int userId, int? accountId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        // Summe direkt in der Datenbank berechnen (SQL SUM/CASE) statt alle Transaktionen des
        // Nutzers ins Backend zu laden und dort in C# zu summieren — bei wachsender
        // Transaktionshistorie skaliert die alte Variante linear mit der Netzwerk-/Deserialisierungs-
        // last, obwohl nur ein einziger Skalarwert gebraucht wird.
        var query = db.Transactions.Where(t => t.UserId == userId && (accountId == null || t.AccountId == accountId));
        return await query.SumAsync(t => t.Type == TransactionType.Income ? t.Amount : -t.Amount);
    }

    // Signierter Netto-Betrag noch ausstehender wiederkehrender Transaktionen für den laufenden
    // Kalendermonat (Income positiv, Expense negativ) — fließt in die Kontostand-Kachel ein, damit
    // man auch am Monatsanfang schon sieht, was am Monatsende voraussichtlich übrig bleibt.
    // Nur Positionen, deren DayOfMonth noch bevorsteht (>= heute), zählen als "ausstehend"; bereits
    // vergangene Tage gelten implizit als bereits gebucht (die reale Buchung ist dann schon Teil
    // des normalen Kontostands). Zusätzlich wird pro Position geprüft, ob im laufenden Monat
    // bereits eine echte Transaktion mit ähnlichem Namen (NormalizePattern/Levenshtein wie
    // CategoryMatcher) und nahezu identischem Betrag (2% Toleranz) existiert — z.B. weil die Bank
    // schon vor dem üblichen Stichtag abgebucht hat — und wird in dem Fall nicht doppelt gezählt.
    public async Task<decimal> GetRecurringForecastAsync(int userId, int? accountId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var now = DateTime.Now;
        var today = now.Day;
        var daysInMonth = DateTime.DaysInMonth(now.Year, now.Month);

        var recurring = await db.RecurringTransactions
            .Where(rt => rt.UserId == userId && rt.IsActive && rt.DayOfMonth != null &&
                         (rt.EndDate == null || rt.EndDate >= now.Date) &&
                         (accountId == null || rt.AccountId == accountId))
            .ToListAsync();

        var upcoming = recurring.Where(rt => Math.Min(rt.DayOfMonth!.Value, daysInMonth) >= today).ToList();
        if (upcoming.Count == 0) return 0m;

        var monthStart = new DateTime(now.Year, now.Month, 1);
        var monthTxns = await db.Transactions
            .Where(t => t.UserId == userId && t.Date >= monthStart && t.Date <= now &&
                        (accountId == null || t.AccountId == accountId))
            .ToListAsync();

        decimal forecast = 0m;
        foreach (var rt in upcoming)
        {
            // Explizite Verknüpfung zur auslösenden Buchung (siehe
            // RecurringTransaction.SourceTransactionId) hat Vorrang vor dem Fuzzy-Fallback: nur
            // wenn genau DIESE Transaktion im laufenden Kalendermonat liegt, gilt die Position als
            // "schon verrechnet" — läge sie in einem früheren Monat (z.B. Regel im August erstellt,
            // Prognose wird im September berechnet), wird im September trotzdem korrekt eine neue,
            // noch ausstehende Abbuchung erwartet.
            if (rt.SourceTransactionId.HasValue)
            {
                var sourceAlreadyThisMonth = monthTxns.Any(t => t.Id == rt.SourceTransactionId.Value);
                if (sourceAlreadyThisMonth) continue;
            }
            // SEPA-Referenzen (Mandatsreferenz/EREF/IBAN) haben Vorrang vor dem Betrag+Text-Fuzzy-
            // Fallback — siehe TransactionMatching.MatchesRecurring für die Priorisierung.
            else if (monthTxns.Any(t => TransactionMatching.MatchesRecurring(t, rt)))
            {
                continue;
            }

            forecast += rt.Type == "Income" ? rt.Amount : -rt.Amount;
        }
        return forecast;
    }

    public async Task<MonthlyTotals> GetCurrentMonthTotalsAsync(int userId, int? accountId = null)
    {
        var now = DateTime.Now;
        await using var db = await factory.CreateDbContextAsync();
        var query = db.Transactions.Where(t => t.UserId == userId &&
                        t.Date.Month == now.Month && t.Date.Year == now.Year &&
                        (accountId == null || t.AccountId == accountId));
        // Zwei einzelne SUM-Abfragen statt eines .ToListAsync() über den ganzen Monat — der
        // Datenbank-Index auf (UserId, Date) trägt hier direkt, ohne die Zeilen ins Backend zu
        // übertragen (siehe GetTotalBalanceAsync für dasselbe Muster).
        var income   = await query.Where(t => t.Type == TransactionType.Income).SumAsync(t => t.Amount);
        var expenses = await query.Where(t => t.Type == TransactionType.Expense).SumAsync(t => t.Amount);
        return new MonthlyTotals(income, expenses);
    }

    // Laufendes Kalenderjahr (1. Januar bis heute), nicht rollierend über 12 Monate — für den
    // Klammer-Zusatz "(X € dieses Jahr)" bei den Einnahmen/Ausgaben-Kacheln im Dashboard.
    public async Task<MonthlyTotals> GetYearToDateTotalsAsync(int userId, int? accountId = null)
    {
        var now = DateTime.Now;
        await using var db = await factory.CreateDbContextAsync();
        var query = db.Transactions.Where(t => t.UserId == userId && t.Date.Year == now.Year &&
                        (accountId == null || t.AccountId == accountId));
        var income   = await query.Where(t => t.Type == TransactionType.Income).SumAsync(t => t.Amount);
        var expenses = await query.Where(t => t.Type == TransactionType.Expense).SumAsync(t => t.Amount);
        return new MonthlyTotals(income, expenses);
    }

    // Gruppiert Transaktionen nach ihrer tatsächlichen Kategorie in zwei Teillisten: solche direkt
    // auf einer Oberkategorie (Parent==null) und solche auf einer Unterkategorie (Parent!=null).
    // Wird von GetCategorySpendingAsync und GetBudgetProgressAsync geteilt, damit die Rollup-Logik
    // (Unterkategorie-Ausgaben fließen in die Summe ihrer Oberkategorie ein) nicht doppelt
    // implementiert wird.
    private static List<CategorySpendingChild> BuildChildBreakdown(IEnumerable<Transaction> txns) =>
        txns.Where(t => t.Category!.ParentCategoryId is not null)
            .GroupBy(t => t.Category!)
            .Select(g => new CategorySpendingChild(g.Key.Id, g.Key.Name, g.Key.Color, g.Sum(t => t.Amount)))
            .OrderByDescending(c => c.Amount)
            .ToList();

    // from/to (beide gesetzt) überschreiben "months" komplett — individueller Zeitraum aus dem
    // Datumsfilter im Dashboard, statt eines der festen Presets (1M/3M/6M/9M/12M).
    // Ausgaben auf einer Unterkategorie (z.B. "Steam") fließen automatisch in die Summe ihrer
    // Oberkategorie ("Games") ein — Charts zeigen standardmäßig nur die Oberkategorie-Ebene, mit
    // der Unterkategorie-Aufschlüsselung in Children für ein optionales Drilldown im Frontend.
    public async Task<CategorySpendingResult> GetCategorySpendingAsync(int userId, int months = 1, int? accountId = null, DateTime? from = null, DateTime? to = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var now       = Now;
        var rangeFrom = from ?? new DateTime(now.Year, now.Month, 1).AddMonths(-(months - 1));
        var rangeTo   = to   ?? now;
        var txns = await db.Transactions
            .Include(t => t.Category)
            .Where(t => t.UserId == userId &&
                        t.Type == TransactionType.Expense &&
                        t.Date >= rangeFrom && t.Date <= rangeTo &&
                        t.CategoryId.HasValue &&
                        (accountId == null || t.AccountId == accountId))
            .ToListAsync();

        // Separates Nachschlagen aller Kategorien (nicht nur die des Nutzers, da eine
        // Unterkategorie theoretisch einer Admin-Default-Oberkategorie zugeordnet sein könnte)
        // statt .ThenInclude(c => c.ParentCategory) — bleibt konsistent mit demselben Muster in
        // BudgetService.GetActualSpendingAsync.
        var allCats = await db.Categories.ToDictionaryAsync(c => c.Id);

        var categories = txns
            .GroupBy(t => t.Category!.ParentCategoryId ?? t.Category!.Id)
            .Select(g =>
            {
                var parent = allCats.GetValueOrDefault(g.Key) ?? g.First().Category!;
                return new CategorySpending(parent.Id, parent.Name, parent.Color, g.Sum(t => t.Amount), BuildChildBreakdown(g));
            })
            .OrderByDescending(c => c.Amount)
            .ToList();

        // Without from/to these are the calendar months of the period. With a custom range they are its sections;
        // if only one end is given (the app always sends both), the missing one is filled in as above, so that
        // every booking counted in the totals falls into one of the buckets.
        var custom = from.HasValue || to.HasValue;
        var buckets = BuildTimeBuckets(now, months, custom ? rangeFrom : null, custom ? rangeTo : null);

        return new CategorySpendingResult(categories, BuildCategoryTrend(txns, allCats, buckets));
    }

    private static CategoryTrend BuildCategoryTrend(
        List<Transaction> txns, Dictionary<int, Category> allCats, List<TimeBucket> buckets)
    {
        var series = txns
            .GroupBy(t => t.CategoryId!.Value)
            .Select(g =>
            {
                var category = g.First().Category!;
                var amounts = new decimal[buckets.Count];
                foreach (var t in g) amounts[buckets.FindIndex(b => b.Contains(t.Date))] += t.Amount;
                var parentName = category.ParentCategoryId is { } parentId
                    ? allCats.GetValueOrDefault(parentId)?.Name
                    : null;
                return new CategoryTrendSeries(category.Id, category.Name, category.Color, category.ParentCategoryId, parentName, amounts);
            })
            .OrderByDescending(s => s.Amounts.Sum())
            .ThenBy(s => s.Id)
            .ToList();

        return new CategoryTrend(buckets.Select(b => b.Label).ToList(), series);
    }

    // One section of a time series. First and Last are calendar days, both inclusive.
    private sealed record TimeBucket(string Label, DateTime First, DateTime Last)
    {
        public bool Contains(DateTime date) => date.Date >= First && date.Date <= Last;
    }

    // The time axis shared by the income/expense trend and the category trend.
    // With from and to: the range in at most 8 sections of equal length (the last one may be shorter).
    // Otherwise: the last "months" calendar months including the current one.
    private static List<TimeBucket> BuildTimeBuckets(DateTime now, int months, DateTime? from, DateTime? to)
    {
        var buckets = new List<TimeBucket>();

        if (from.HasValue && to.HasValue)
        {
            var rangeFrom = from.Value.Date;
            var rangeTo   = to.Value.Date;
            var totalDays = Math.Max(1, (rangeTo - rangeFrom).Days + 1);

            const int maxBuckets = 8;
            var bucketDays = Math.Max(1, (int)Math.Ceiling(totalDays / (double)maxBuckets));
            var bucketCount = (int)Math.Ceiling(totalDays / (double)bucketDays);

            for (int b = 0; b < bucketCount; b++)
            {
                var bucketStart = rangeFrom.AddDays(b * bucketDays);
                // The last section ends with the range. Its full length is never calculated: it can lie after the year 9999.
                var bucketEnd   = b == bucketCount - 1 ? rangeTo : bucketStart.AddDays(bucketDays - 1);
                var label = bucketDays <= 1
                    ? bucketStart.ToString("dd.MM")
                    : $"{bucketStart:dd.MM}–{bucketEnd:dd.MM}";
                buckets.Add(new TimeBucket(label, bucketStart, bucketEnd));
            }
            return buckets;
        }

        for (int i = months - 1; i >= 0; i--)
        {
            var m     = now.AddMonths(-i);
            var first = new DateTime(m.Year, m.Month, 1);
            buckets.Add(new TimeBucket(
                m.ToString("MMM", System.Globalization.CultureInfo.GetCultureInfo("de-DE")),
                first,
                first.AddMonths(1).AddDays(-1)));
        }
        return buckets;
    }

    public async Task<List<MonthlyTrend>> GetMonthTrendAsync(int userId, int months = 12, int? accountId = null, DateTime? from = null, DateTime? to = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var now = Now;
        var query = db.Transactions.Where(t => t.UserId == userId && (accountId == null || t.AccountId == accountId));

        // A custom range (date filter of the dashboard) applies only if both ends are given. Otherwise the period
        // starts on the 1st of the earliest month, not "today minus N months", so each month is counted as a whole
        // (including bookings of the current month that are dated later than today).
        // TransactionService.GetByTypeAndRangeAsync lists the bookings behind the tiles with the same start, keep in step.
        if (from.HasValue && to.HasValue)
        {
            var rangeFrom = from.Value.Date;
            var rangeTo   = to.Value.Date;
            query = query.Where(t => t.Date >= rangeFrom && t.Date <= rangeTo);
        }
        else
        {
            var defaultFrom = new DateTime(now.Year, now.Month, 1).AddMonths(-(months - 1));
            query = query.Where(t => t.Date >= defaultFrom);
        }
        var txns = await query.ToListAsync();

        return BuildTimeBuckets(now, months, from, to)
            .Select(b =>
            {
                var grp = txns.Where(t => b.Contains(t.Date)).ToList();
                return new MonthlyTrend(
                    b.Label,
                    grp.Where(t => t.Type == TransactionType.Income).Sum(t => t.Amount),
                    grp.Where(t => t.Type == TransactionType.Expense).Sum(t => t.Amount));
            })
            .ToList();
    }

    public async Task<List<Transaction>> GetRecentTransactionsAsync(int userId, int count = 5, int? accountId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Transactions
            .Include(t => t.Category)
            .Where(t => t.UserId == userId && (accountId == null || t.AccountId == accountId))
            .OrderByDescending(t => t.Date)
            .ThenByDescending(t => t.Id)
            .Take(count)
            .ToListAsync();
    }

    public async Task<List<BudgetStatus>> GetBudgetProgressAsync(int userId, int month, int year)
    {
        await using var db = await factory.CreateDbContextAsync();
        var budgets  = await db.Budgets.Include(b => b.Category)
            .Where(b => b.UserId == userId && b.Month == month && b.Year == year)
            .ToListAsync();
        var txns = await db.Transactions
            .Include(t => t.Category)
            .Where(t => t.UserId == userId && t.Type == TransactionType.Expense &&
                        t.Date.Month == month && t.Date.Year == year && t.CategoryId.HasValue)
            .ToListAsync();

        // Budgets existieren nur auf Oberkategorien-Ebene (BudgetService.UpsertAsync erzwingt
        // das), daher ist "effektive Oberkategorie" hier immer entweder b.CategoryId selbst oder
        // eine Unterkategorie, deren ParentCategoryId auf b.CategoryId zeigt.
        var byEffectiveParent = txns
            .GroupBy(t => t.Category!.ParentCategoryId ?? t.Category!.Id)
            .ToDictionary(g => g.Key, g => g.ToList());

        return budgets.Select(b =>
        {
            var group = byEffectiveParent.GetValueOrDefault(b.CategoryId) ?? [];
            var actual = group.Sum(t => t.Amount);
            return new BudgetStatus(b, actual, BuildChildBreakdown(group));
        }).ToList();
    }

    public async Task<string?> GetDashboardLayoutAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        return user?.DashboardLayoutJson;
    }

    public async Task UpdateDashboardLayoutAsync(int userId, string layoutJson)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user != null)
        {
            user.DashboardLayoutJson = layoutJson;
            await db.SaveChangesAsync();
        }
    }
}
