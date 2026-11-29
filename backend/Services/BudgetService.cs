using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public class BudgetService(IDbContextFactory<AppDbContext> factory)
{
    public async Task<List<Budget>> GetByMonthAsync(int userId, int month, int year)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Budgets
            .Include(b => b.Category)
            .Where(b => b.UserId == userId && b.Month == month && b.Year == year)
            .ToListAsync();
    }

    public async Task<Klarix.Api.Security.AppError?> UpsertAsync(Budget budget)
    {
        await using var db = await factory.CreateDbContextAsync();

        if (!await OwnershipGuard.CanUseCategoryAsync(db, budget.UserId, budget.CategoryId))
            return OwnershipGuard.NotOwned($"Kategorie {budget.CategoryId}");

        // Budgets gelten ausschließlich für Oberkategorien — eine Unterkategorie-Ausgabe fließt
        // stattdessen über GetActualSpendingAsync in den Ist-Wert der Oberkategorie mit ein.
        var category = await db.Categories.FindAsync(budget.CategoryId);
        if (category is not null && category.ParentCategoryId is not null)
            return new Klarix.Api.Security.AppError(Klarix.Api.Security.ErrorCodes.BudgetSubcategory,
                "Budgets können nur für Oberkategorien angelegt werden, nicht für Unterkategorien.");

        var existing = await db.Budgets.FirstOrDefaultAsync(b =>
            b.UserId == budget.UserId &&
            b.CategoryId == budget.CategoryId &&
            b.Month == budget.Month &&
            b.Year == budget.Year);

        if (existing is null)
            db.Budgets.Add(budget);
        else
            existing.PlannedAmount = budget.PlannedAmount;

        await db.SaveChangesAsync();
        return null;
    }

    public async Task DeleteAsync(int userId, int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var budget = await db.Budgets.FirstOrDefaultAsync(b => b.Id == id && b.UserId == userId);
        if (budget is not null)
        {
            db.Budgets.Remove(budget);
            await db.SaveChangesAsync();
        }
    }

    // Gruppiert nach "effektiver Oberkategorie" (ParentCategoryId ?? eigene Id), damit Ausgaben auf
    // einer Unterkategorie (z.B. "Steam") automatisch in das Budget ihrer Oberkategorie (z.B.
    // "Games") einfließen — Budgets existieren per Definition nur auf Oberkategorien-Ebene
    // (siehe UpsertAsync), daher ist das Dictionary immer nach Oberkategorie-Id verschlüsselt.
    // accountId != null: only the bookings of that account count (null = all accounts).
    public async Task<Dictionary<int, decimal>> GetActualSpendingAsync(int userId, int month, int year, int? accountId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var txns = await db.Transactions
            .Where(t => t.UserId == userId &&
                        t.Type == TransactionType.Expense &&
                        t.Date.Month == month &&
                        t.Date.Year == year &&
                        t.CategoryId.HasValue &&
                        (accountId == null || t.AccountId == accountId))
            .ToListAsync();

        var catParents = await db.Categories
            .Select(c => new { c.Id, c.ParentCategoryId })
            .ToDictionaryAsync(c => c.Id, c => c.ParentCategoryId);

        return txns
            .GroupBy(t => catParents.GetValueOrDefault(t.CategoryId!.Value) ?? t.CategoryId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(t => t.Amount));
    }
}
