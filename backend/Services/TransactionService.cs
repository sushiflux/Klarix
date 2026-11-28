using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public record TransactionWithSuggestion(Transaction Transaction, Category? SuggestedCategory);

public class TransactionService(IDbContextFactory<AppDbContext> factory)
{
    public async Task<List<Transaction>> GetAllAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Transactions
            .Include(t => t.Category).ThenInclude(c => c!.ParentCategory)
            .Include(t => t.Account)
            .Where(t => t.UserId == userId)
            .OrderByDescending(t => t.Date)
            .ThenByDescending(t => t.Id)
            .ToListAsync();
    }

    // Für den Klick auf die Einnahmen/Ausgaben-Kachel im Dashboard (Transaktionsliste des
    // gewählten Analysen-Zeitraums) — gleiches from/to-vs-months-Muster wie
    // DashboardService.GetMonthTrendAsync, damit derselbe Zeitraum-Filter (Presets oder
    // individuelles Datum) konsistent auch hier gilt: immer ab dem 1. des am weitesten
    // zurückliegenden Monats, auch bei months==1 (echter Kalendermonat, kein rollierendes Fenster).
    public async Task<List<Transaction>> GetByTypeAndRangeAsync(
        int userId, TransactionType type, int? accountId, int months, DateTime? from, DateTime? to)
    {
        await using var db = await factory.CreateDbContextAsync();
        var rangeFrom = from ?? new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1).AddMonths(-(months - 1));
        var rangeTo   = to   ?? DateTime.Now;

        return await db.Transactions
            .Include(t => t.Category).ThenInclude(c => c!.ParentCategory)
            .Include(t => t.Account)
            .Where(t => t.UserId == userId && t.Type == type &&
                        t.Date >= rangeFrom && t.Date <= rangeTo &&
                        (accountId == null || t.AccountId == accountId))
            .OrderByDescending(t => t.Date)
            .ThenByDescending(t => t.Id)
            .ToListAsync();
    }

    // Für Transaktionen ohne Kategorie (bzw. auf "Keine Kategorie") wird zusätzlich ein
    // Kategorie-Vorschlag berechnet — derselbe CategoryMatcher wie beim Bank-Sync
    // (BankSyncService), nur nachträglich auf bereits gespeicherte Transaktionen angewendet statt
    // beim Import. Wird direkt in der Kategorie-Spalte der Transaktionsliste angezeigt.
    public async Task<List<TransactionWithSuggestion>> GetAllWithSuggestionsAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var txns = await db.Transactions
            .Include(t => t.Category).ThenInclude(c => c!.ParentCategory)
            .Include(t => t.Account)
            .Where(t => t.UserId == userId)
            .OrderByDescending(t => t.Date)
            .ThenByDescending(t => t.Id)
            .ToListAsync();

        var rules = await db.CategoryRules
            .Where(r => r.UserId == userId && r.CategoryId != null)
            .Select(r => new CategoryRuleInfo(r.Pattern, r.CategoryId!.Value, r.MatchCount, r.LastUsed))
            .ToListAsync();

        var unbekanntId = await GetUnbekanntCategoryIdAsync(db, userId);
        var categoriesById = await db.Categories
            .Where(c => c.UserId == userId)
            .ToDictionaryAsync(c => c.Id);

        return txns.Select(t =>
        {
            var needsSuggestion = t.CategoryId is null || t.CategoryId == unbekanntId;
            var suggestedId = needsSuggestion ? CategoryMatcher.Match(t.Description, rules) : null;
            // Ein Vorschlag, der zufällig wieder auf "Keine Kategorie" zeigt, bringt keinen Mehrwert.
            if (suggestedId == unbekanntId) suggestedId = null;
            var suggestion = suggestedId.HasValue ? categoriesById.GetValueOrDefault(suggestedId.Value) : null;
            return new TransactionWithSuggestion(t, suggestion);
        }).ToList();
    }

    public async Task<(Transaction? Result, AppError? Error)> UpdateAsync(Transaction tx)
    {
        await using var db = await factory.CreateDbContextAsync();
        var existing = await db.Transactions.FindAsync(tx.Id);
        if (existing is null || existing.UserId != tx.UserId) return (null, null);

        // Von der Bank synchronisierte Transaktionen dürfen nur noch umkategorisiert werden —
        // alle anderen Felder bleiben unangetastet, damit sie den echten Bankdaten treu bleiben,
        // selbst wenn der Client (versehentlich oder absichtlich) mehr im Payload schickt. Gleiche
        // Sperre gilt für JEDE Transaktion auf einem inzwischen FinTS-verknüpften Konto, auch wenn
        // sie selbst (noch) nicht IsBankSynced ist (z.B. manuell erfasst, bevor die Bankverbindung
        // eingerichtet wurde) — sonst könnte man Kontoauszüge über den Umweg "bearbeiten" verfälschen.
        var isLocked = existing.IsBankSynced || await IsAccountBankLinkedAsync(db, existing.AccountId);

        // Only references that are actually applied are checked (account/debt are ignored on
        // locked transactions). The user's own "Keine Kategorie" fallback is always allowed.
        var unbekanntId = await GetUnbekanntCategoryIdAsync(db, tx.UserId);
        var refError = await OwnershipGuard.CheckAsync(db, tx.UserId,
            accountId:  isLocked ? null : tx.AccountId,
            categoryId: tx.CategoryId == unbekanntId ? null : tx.CategoryId,
            debtId:     isLocked ? null : tx.DebtId);
        if (refError is not null) return (null, refError);

        if (!isLocked)
        {
            existing.Amount      = tx.Amount;
            existing.Description = tx.Description;
            existing.Date        = tx.Date;
            existing.AccountId   = tx.AccountId;
            existing.DebtId      = tx.DebtId;
            existing.Type        = tx.Type;
            existing.Notes       = tx.Notes;
        }

        existing.CategoryId = tx.CategoryId ?? unbekanntId;

        if (existing.CategoryId.HasValue)
            await UpsertRuleAsync(db, tx.UserId, existing.Description, existing.CategoryId.Value);

        await db.SaveChangesAsync();
        return (existing, null);
    }

    // The user's own "Keine Kategorie" fallback (every user owns one, see DatabaseSeeder).
    private static Task<int?> GetUnbekanntCategoryIdAsync(AppDbContext db, int userId) =>
        DatabaseSeeder.FindUnbekanntCategoryIdAsync(db, userId);

    private static async Task UpsertRuleAsync(AppDbContext db, int userId, string description, int categoryId)
    {
        var pattern = TransactionMatching.NormalizePattern(description);
        if (string.IsNullOrEmpty(pattern)) return;

        var rule = await db.CategoryRules
            .FirstOrDefaultAsync(r => r.UserId == userId && r.Pattern == pattern);

        if (rule is null)
        {
            db.CategoryRules.Add(new CategoryRule
            {
                UserId     = userId,
                Pattern    = pattern,
                CategoryId = categoryId,
                MatchCount = 1,
                LastUsed   = DateTime.UtcNow,
            });
        }
        else
        {
            rule.CategoryId = categoryId;
            rule.MatchCount++;
            rule.LastUsed = DateTime.UtcNow;
        }
    }

    public async Task<(bool Found, bool Locked)> DeleteAsync(int id, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var tx = await db.Transactions.FindAsync(id);
        if (tx is null || tx.UserId != userId) return (false, false);
        if (tx.IsBankSynced || await IsAccountBankLinkedAsync(db, tx.AccountId)) return (true, true);
        db.Transactions.Remove(tx);
        await db.SaveChangesAsync();
        return (true, false);
    }

    // Von der Bank synchronisierte Transaktionen (und jede weitere Transaktion auf einem FinTS-
    // verknüpften Konto, siehe UpdateAsync) werden bei Bulk-/Alle-löschen stillschweigend
    // übersprungen (nicht Teil der Auswahl-Menge) statt die ganze Aktion abzubrechen — der
    // zurückgegebene Count spiegelt nur die tatsächlich gelöschten Transaktionen wider.
    public async Task<int> BulkDeleteAsync(List<int> ids, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var lockedAccounts = await GetBankLinkedAccountIdsAsync(db, userId);
        var txns = await db.Transactions
            .Where(t => t.UserId == userId && ids.Contains(t.Id) && !t.IsBankSynced)
            .ToListAsync();
        var deletable = txns.Where(t => !(t.AccountId.HasValue && lockedAccounts.Contains(t.AccountId.Value))).ToList();
        db.Transactions.RemoveRange(deletable);
        await db.SaveChangesAsync();
        return deletable.Count;
    }

    public async Task<int> DeleteAllAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var lockedAccounts = (await GetBankLinkedAccountIdsAsync(db, userId)).ToList();
        return await db.Transactions
            .Where(t => t.UserId == userId && !t.IsBankSynced
                     && !(t.AccountId.HasValue && lockedAccounts.Contains(t.AccountId.Value)))
            .ExecuteDeleteAsync();
    }

    private static async Task<bool> IsAccountBankLinkedAsync(AppDbContext db, int? accountId) =>
        accountId.HasValue && await db.BankConnectionAccounts.AnyAsync(bca => bca.AccountId == accountId && bca.IsActive);

    private static async Task<HashSet<int>> GetBankLinkedAccountIdsAsync(AppDbContext db, int userId) =>
        (await db.BankConnectionAccounts
            .Where(bca => bca.BankConnection.UserId == userId && bca.AccountId.HasValue && bca.IsActive)
            .Select(bca => bca.AccountId!.Value)
            .ToListAsync())
            .ToHashSet();

    public async Task<(int Updated, AppError? Error)> BulkUpdateCategoryAsync(List<int> ids, int? categoryId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var unbekanntId = await GetUnbekanntCategoryIdAsync(db, userId);
        if (categoryId is { } c && c != unbekanntId && !await OwnershipGuard.CanUseCategoryAsync(db, userId, c))
            return (0, OwnershipGuard.NotOwned($"Kategorie {c}"));
        var resolvedCategoryId = categoryId ?? unbekanntId;
        var txns = await db.Transactions
            .Where(t => t.UserId == userId && ids.Contains(t.Id))
            .ToListAsync();
        foreach (var tx in txns)
            tx.CategoryId = resolvedCategoryId;
        await db.SaveChangesAsync();
        return (txns.Count, null);
    }
}
