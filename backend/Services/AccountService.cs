using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public record AccountSummary(Account Account, decimal Balance, decimal? BankBalance, DateTime? BankBalanceAt, decimal? PendingAmount, decimal? UpcomingAmount, bool IsBankLinked);

public class AccountService(IDbContextFactory<AppDbContext> factory)
{
    public async Task<List<AccountSummary>> GetWithBalancesAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var accounts = await db.Accounts
            .Where(a => a.UserId == userId)
            .OrderBy(a => a.IsDefault ? 0 : 1)
            .ThenBy(a => a.Name)
            .ToListAsync();

        // Saldo pro Konto direkt in der Datenbank aggregieren (GROUP BY AccountId, SUM CASE) statt
        // alle Transaktionen des Nutzers ins Backend zu laden und dort client-seitig zu gruppieren
        // — bei vielen Konten/Transaktionen skaliert das alte Muster mit der gesamten
        // Transaktionsmenge, obwohl nur ein Saldo pro Konto gebraucht wird (gleiches Muster wie
        // DashboardService.GetTotalBalanceAsync).
        var balancesByAccount = await db.Transactions
            .Where(t => t.UserId == userId && t.AccountId.HasValue)
            .GroupBy(t => t.AccountId!.Value)
            .Select(g => new { AccountId = g.Key, Balance = g.Sum(t => t.Type == TransactionType.Income ? t.Amount : -t.Amount) })
            .ToDictionaryAsync(x => x.AccountId, x => x.Balance);

        // Unabhängig davon, ob schon mal erfolgreich gesynct wurde (LastBankBalance kann
        // trotzdem null sein) — IsBankLinked entscheidet, ob manuelle Erfassung/CSV-Import
        // für dieses Konto gesperrt sind (siehe TransactionService.CreateAsync/ImportService).
        // Eine BankConnection kann jetzt mehrere Konten bedienen — der Sync-Stand pro Konto lebt
        // auf BankConnectionAccount, nicht mehr auf BankConnection selbst.
        var bankConns = await db.BankConnectionAccounts
            .Where(bca => bca.BankConnection.UserId == userId && bca.AccountId.HasValue && bca.IsActive)
            .Select(bca => new { bca.AccountId, bca.LastBankBalance, bca.LastSync, bca.LastPendingAmount, bca.LastUpcomingAmount })
            .ToListAsync();

        return accounts.Select(a =>
        {
            var balance = balancesByAccount.GetValueOrDefault(a.Id);
            var bc      = bankConns.FirstOrDefault(b => b.AccountId == a.Id);
            return new AccountSummary(a, balance, bc?.LastBankBalance, bc?.LastSync, bc?.LastPendingAmount, bc?.LastUpcomingAmount, bc is not null);
        }).ToList();
    }

    public async Task<Account> CreateAsync(Account account)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (!await db.Accounts.AnyAsync(a => a.UserId == account.UserId))
            account.IsDefault = true;
        db.Accounts.Add(account);
        await db.SaveChangesAsync();
        return account;
    }

    public async Task<Account?> UpdateAsync(Account account)
    {
        await using var db = await factory.CreateDbContextAsync();
        var existing = await db.Accounts.FindAsync(account.Id);
        if (existing is null || existing.UserId != account.UserId) return null;

        existing.Name  = account.Name;
        existing.Type  = account.Type;
        existing.Color = account.Color;

        if (account.IsDefault)
        {
            await db.Accounts
                .Where(a => a.UserId == account.UserId && a.Id != account.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.IsDefault, false));
            existing.IsDefault = true;
        }

        await db.SaveChangesAsync();
        return existing;
    }

    public async Task<bool> UpdateCurrentBalanceAsync(int id, decimal balance, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var account = await db.Accounts.FindAsync(id);
        if (account is null || account.UserId != userId) return false;
        account.CurrentBalance = balance;
        await db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteAsync(int id, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var account = await db.Accounts.FindAsync(id);
        if (account is null || account.UserId != userId) return false;

        // Transaktionen kommen ausschließlich vom Bank-Sync und sind ohne ihr Konto bedeutungslos
        // — IMMER mitlöschen, unabhängig davon, ob noch eine aktive BankConnectionAccount-Zeile
        // existiert. Vorher hing das Löschen der Transaktionen an bankConnAcc != null — verlor ein
        // Konto seine Zuordnung aus anderem Grund (z.B. Migrationsfehler), blieben beim Löschen des
        // Kontos 231 verwaiste Transaktionen mit AccountId=NULL zurück (per SetNull-FK statt
        // gelöscht), beobachtet und in der Datenbank verifiziert, nicht nur angenommen.
        await db.Transactions
            .Where(t => t.AccountId == id && t.UserId == userId)
            .ExecuteDeleteAsync();

        // Wiederkehrende Regeln (RecurringTransaction) sind ebenfalls kontogebunden
        // (RecurringTransaction.AccountId, SetNull-FK) — ohne ihr Konto sind sie bedeutungslose
        // Karteileichen (die Prognose/der Kalender im Wiederkehrend-Feature würde sie sonst
        // weiterhin als kontolose Regel anzeigen), also ebenfalls mitlöschen statt zu verwaisen.
        await db.RecurringTransactions
            .Where(rt => rt.AccountId == id && rt.UserId == userId)
            .ExecuteDeleteAsync();

        // Zuordnung (BankConnectionAccount) mitsamt der BankConnection entfernen, falls es die
        // letzte verbleibende Konto-Zuordnung war — sie kann noch andere Konten (z.B.
        // Tagesgeld/Gemeinschaftskonto) desselben Bank-Logins bedienen, die von diesem Löschen
        // unberührt bleiben sollen.
        var bankConnAcc = await db.BankConnectionAccounts
            .FirstOrDefaultAsync(bca => bca.AccountId == id);
        if (bankConnAcc is not null)
        {
            db.BankConnectionAccounts.Remove(bankConnAcc);

            var remaining = await db.BankConnectionAccounts
                .CountAsync(bca => bca.BankConnectionId == bankConnAcc.BankConnectionId && bca.Id != bankConnAcc.Id);
            if (remaining == 0)
            {
                var conn = await db.BankConnections.FindAsync(bankConnAcc.BankConnectionId);
                if (conn is not null) db.BankConnections.Remove(conn);
            }
        }

        db.Accounts.Remove(account);
        await db.SaveChangesAsync();
        return true;
    }
}
