using Klarix.Api.Data;
using Klarix.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

// Every foreign key taken from a request (AccountId, CategoryId, DebtId, LenderId, source
// transaction, ...) must point at something the caller may use. Without this, a user could attach
// their own row to another user's account or category, and the list endpoints (which include the
// referenced row) would then hand out that foreign account's name, colour and balance.
public static class OwnershipGuard
{
    public static AppError NotOwned(string what) =>
        new(ErrorCodes.ForeignReference, $"{what} wurde nicht gefunden oder gehört nicht zu deinem Konto.");

    public static Task<bool> OwnsAccountAsync(AppDbContext db, int userId, int accountId) =>
        db.Accounts.AnyAsync(a => a.Id == accountId && a.UserId == userId);

    public static Task<bool> OwnsDebtAsync(AppDbContext db, int userId, int debtId) =>
        db.Debts.AnyAsync(d => d.Id == debtId && d.UserId == userId);

    public static Task<bool> OwnsLenderAsync(AppDbContext db, int userId, int lenderId) =>
        db.Lenders.AnyAsync(l => l.Id == lenderId && l.UserId == userId);

    public static Task<bool> OwnsTransactionAsync(AppDbContext db, int userId, int transactionId) =>
        db.Transactions.AnyAsync(t => t.Id == transactionId && t.UserId == userId);

    // Usable categories are exactly the ones CategoryService.GetAllAsync shows the user: their own
    // plus the administrators' shared categories. Every user's own "Keine Kategorie" is their own
    // category, so it needs no special case. Keep both in sync if that sharing model changes.
    public static async Task<bool> CanUseCategoryAsync(AppDbContext db, int userId, int categoryId)
    {
        var ownerId = await db.Categories.Where(c => c.Id == categoryId).Select(c => (int?)c.UserId).FirstOrDefaultAsync();
        if (ownerId is null) return false;
        if (ownerId == userId) return true;
        return await db.Users.AnyAsync(u => u.Id == ownerId && u.Role == "Administrator");
    }

    // Checks the optional references in one place; returns the first violation.
    public static async Task<AppError?> CheckAsync(AppDbContext db, int userId,
        int? accountId = null, int? categoryId = null, int? debtId = null, int? lenderId = null, int? transactionId = null)
    {
        if (accountId is { } a && !await OwnsAccountAsync(db, userId, a)) return NotOwned($"Konto {a}");
        if (categoryId is { } c && !await CanUseCategoryAsync(db, userId, c)) return NotOwned($"Kategorie {c}");
        if (debtId is { } d && !await OwnsDebtAsync(db, userId, d)) return NotOwned($"Kredit {d}");
        if (lenderId is { } l && !await OwnsLenderAsync(db, userId, l)) return NotOwned($"Kreditgeber {l}");
        if (transactionId is { } t && !await OwnsTransactionAsync(db, userId, t)) return NotOwned($"Transaktion {t}");
        return null;
    }
}
