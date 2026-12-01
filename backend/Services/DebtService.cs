using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public class DebtService(IDbContextFactory<AppDbContext> factory)
{
    // accountId (optional): the loans of that account plus the loans without an account (those belong to no
    // account and show everywhere). Without it: all loans. An id of someone else's account matches none of
    // the caller's loans, so it leaks nothing and only the unassigned ones are returned.
    public async Task<List<Debt>> GetAllAsync(int userId, int? accountId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Debts
            .Where(d => d.UserId == userId)
            .Where(d => accountId == null || d.AccountId == null || d.AccountId == accountId)
            .Include(d => d.Lender)
            .OrderBy(d => d.CreatedAt)
            .ToListAsync();
    }

    public async Task<(Debt? Result, Klarix.Api.Security.AppError? Error)> CreateAsync(int userId, DebtInput input)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await OwnershipGuard.CheckAsync(db, userId, lenderId: input.LenderId) is { } refError)
            return (null, refError);
        var debt = new Debt
        {
            UserId            = userId,
            Name              = input.Name,
            OriginalAmount    = input.OriginalAmount,
            RemainingAmount   = input.RemainingAmount,
            InterestRate      = input.InterestRate,
            IntroInterestRate = input.IntroInterestRate,
            IntroMonths       = input.IntroMonths,
            MonthlyPayment    = input.MonthlyPayment,
            StartDate         = input.StartDate,
            Notes             = input.Notes,
            Color             = input.Color,
            LenderId          = input.LenderId,
            AccountId         = input.AccountId,
        };
        db.Debts.Add(debt);
        await db.SaveChangesAsync();
        return (debt, null);
    }

    public async Task<(Debt? Result, Klarix.Api.Security.AppError? Error)> UpdateAsync(int userId, int id, DebtInput input)
    {
        await using var db = await factory.CreateDbContextAsync();
        var debt = await db.Debts.FirstOrDefaultAsync(d => d.Id == id && d.UserId == userId);
        if (debt is null) return (null, null);
        if (await OwnershipGuard.CheckAsync(db, userId, lenderId: input.LenderId) is { } refError)
            return (null, refError);

        debt.Name              = input.Name;
        debt.OriginalAmount    = input.OriginalAmount;
        debt.RemainingAmount   = input.RemainingAmount;
        debt.InterestRate      = input.InterestRate;
        debt.IntroInterestRate = input.IntroInterestRate;
        debt.IntroMonths       = input.IntroMonths;
        debt.MonthlyPayment    = input.MonthlyPayment;
        debt.StartDate         = input.StartDate;
        debt.Notes             = input.Notes;
        debt.Color             = input.Color;
        debt.LenderId          = input.LenderId;
        debt.AccountId         = input.AccountId;

        await db.SaveChangesAsync();
        return (debt, null);
    }

    // True when the account exists and belongs to the user (for the optional accountId of a loan).
    public async Task<bool> OwnsAccountAsync(int userId, int accountId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await OwnershipGuard.OwnsAccountAsync(db, userId, accountId);
    }

    public async Task<bool> DeleteAsync(int userId, int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var debt = await db.Debts.FirstOrDefaultAsync(d => d.Id == id && d.UserId == userId);
        if (debt is null) return false;
        db.Debts.Remove(debt);
        await db.SaveChangesAsync();
        return true;
    }

    public async Task<Debt?> PayAsync(int userId, int id, decimal amount, bool isSonderzahlung)
    {
        await using var db = await factory.CreateDbContextAsync();
        var debt = await db.Debts.FirstOrDefaultAsync(d => d.Id == id && d.UserId == userId);
        if (debt is null) return null;

        if (isSonderzahlung)
        {
            // Extra payment goes entirely to principal
            debt.RemainingAmount = Math.Max(0, debt.RemainingAmount - amount);
        }
        else
        {
            // Regular payment: interest accrues first, remainder reduces principal
            var monthlyRate      = debt.InterestRate / 100m / 12m;
            var interestPortion  = debt.RemainingAmount * monthlyRate;
            var principalPortion = Math.Max(0, amount - interestPortion);
            debt.RemainingAmount = Math.Max(0, debt.RemainingAmount - principalPortion);
        }

        await db.SaveChangesAsync();
        return debt;
    }
}

public record DebtInput(
    string   Name,
    decimal  OriginalAmount,
    decimal  RemainingAmount,
    decimal  InterestRate,
    decimal? IntroInterestRate,
    int?     IntroMonths,
    decimal  MonthlyPayment,
    DateOnly StartDate,
    string?  Notes,
    string   Color,
    int?     LenderId,
    int?     AccountId = null
);
