using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Localization;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public class CategoryService(IDbContextFactory<AppDbContext> factory)
{
    public async Task<List<Category>> GetAllAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var adminIds = await db.Users.Where(u => u.Role == "Administrator").Select(u => u.Id).ToListAsync();
        var categories = await db.Categories
            .Where(c => (adminIds.Contains(c.UserId) || c.UserId == userId) && c.Name != "Keine Kategorie")
            .ToListAsync();
        // Sorted in memory: SQLite would sort names by bytes (see TextOrder).
        return categories.OrderBy(c => c.Name, TextOrder.Comparer).ThenBy(c => c.Id).ToList();
    }

    // Prüft die 2-Ebenen-Invariante für ein gewünschtes ParentCategoryId: die Zielkategorie muss
    // existieren, demselben Nutzer gehören und selbst KEINE Oberkategorie haben (sonst entstünde
    // eine 3-Ebenen-Kette, z.B. Steam -> Games -> irgendwas). Gibt bei Verstoß eine Fehlermeldung
    // zurück, sonst null.
    private static async Task<Msg?> ValidateParentAsync(AppDbContext db, int userId, int? parentCategoryId, int? selfId)
    {
        if (parentCategoryId is null) return null;
        if (parentCategoryId == selfId) return Messages.Finance.CategoryOwnParent;

        var parent = await db.Categories.FindAsync(parentCategoryId.Value);
        if (parent is null || parent.UserId != userId)
            return Messages.Finance.CategoryParentNotFound;
        if (parent.ParentCategoryId is not null)
            return Messages.Finance.CategoryOnlyTwoLevels;

        return null;
    }

    public async Task<(Category? Result, Msg? Error)> CreateAsync(Category cat)
    {
        await using var db = await factory.CreateDbContextAsync();

        var parentError = await ValidateParentAsync(db, cat.UserId, cat.ParentCategoryId, null);
        if (parentError is not null) return (null, parentError);

        db.Categories.Add(cat);
        await db.SaveChangesAsync();
        return (cat, null);
    }

    public async Task<(Category? Result, Msg? Error)> UpdateAsync(Category cat)
    {
        await using var db = await factory.CreateDbContextAsync();
        var existing = await db.Categories.FindAsync(cat.Id);
        if (existing is null || existing.UserId != cat.UserId || existing.IsDefault)
            return (null, null); // Kein spezifischer Fehlertext — Controller behält das bisherige NotFound()-Verhalten bei.

        if (existing.ParentCategoryId != cat.ParentCategoryId)
        {
            var parentError = await ValidateParentAsync(db, cat.UserId, cat.ParentCategoryId, cat.Id);
            if (parentError is not null) return (null, parentError);

            if (cat.ParentCategoryId is not null)
            {
                // Eine Kategorie mit vorhandenen Kindern darf nicht selbst zur Unterkategorie
                // werden (verhindert 3-Ebenen-Ketten aus der anderen Richtung).
                var hasChildren = await db.Categories.AnyAsync(c => c.ParentCategoryId == cat.Id);
                if (hasChildren)
                    return (null, Messages.Finance.CategoryHasChildrenCannotNest);

                // Budgets sind ausschließlich für Oberkategorien vorgesehen — eine Kategorie mit
                // bestehendem Budget darf nicht zur Unterkategorie werden.
                var hasBudget = await db.Budgets.AnyAsync(b => b.CategoryId == cat.Id);
                if (hasBudget)
                    return (null, Messages.Finance.CategoryHasBudgetCannotNest);
            }
        }

        existing.Name             = cat.Name;
        existing.Color            = cat.Color;
        existing.Icon             = cat.Icon;
        existing.ParentCategoryId = cat.ParentCategoryId;

        await db.SaveChangesAsync();
        return (existing, null);
    }

    public async Task<(bool Found, bool Locked, Msg? Error)> DeleteAsync(int id, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var cat = await db.Categories.FindAsync(id);
        if (cat is null || cat.UserId != userId || cat.IsDefault) return (false, false, null);

        var hasChildren = await db.Categories.AnyAsync(c => c.ParentCategoryId == id);
        if (hasChildren)
            return (true, true, Messages.Finance.CategoryHasChildrenCannotDelete);

        // Explicit instead of relying on the DB cascade, so the result does not depend on how the
        // Budget -> Category FK is configured.
        var budgets = await db.Budgets.Where(b => b.CategoryId == id).ToListAsync();
        db.Budgets.RemoveRange(budgets);
        db.Categories.Remove(cat);
        await db.SaveChangesAsync();
        return (true, false, null);
    }
}
