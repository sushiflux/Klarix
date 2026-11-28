using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public class GoalService(IDbContextFactory<AppDbContext> factory)
{
    public async Task<List<Goal>> GetAllAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Goals
            .Where(g => g.UserId == userId)
            .OrderBy(g => g.CreatedAt)
            .ToListAsync();
    }

    public async Task<Goal> CreateAsync(int userId, GoalInput input)
    {
        await using var db = await factory.CreateDbContextAsync();
        var goal = new Goal
        {
            UserId        = userId,
            Name          = input.Name,
            TargetAmount  = input.TargetAmount,
            CurrentAmount = input.CurrentAmount,
            Deadline      = input.Deadline,
            Color         = input.Color,
            Icon          = input.Icon,
            Notes         = input.Notes,
        };
        db.Goals.Add(goal);
        await db.SaveChangesAsync();
        return goal;
    }

    public async Task<Goal?> UpdateAsync(int userId, int id, GoalInput input)
    {
        await using var db = await factory.CreateDbContextAsync();
        var goal = await db.Goals.FirstOrDefaultAsync(g => g.Id == id && g.UserId == userId);
        if (goal is null) return null;

        goal.Name          = input.Name;
        goal.TargetAmount  = input.TargetAmount;
        goal.CurrentAmount = input.CurrentAmount;
        goal.Deadline      = input.Deadline;
        goal.Color         = input.Color;
        goal.Icon          = input.Icon;
        goal.Notes         = input.Notes;

        await db.SaveChangesAsync();
        return goal;
    }

    public async Task<bool> DeleteAsync(int userId, int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var goal = await db.Goals.FirstOrDefaultAsync(g => g.Id == id && g.UserId == userId);
        if (goal is null) return false;
        db.Goals.Remove(goal);
        await db.SaveChangesAsync();
        return true;
    }

    public async Task<Goal?> DepositAsync(int userId, int id, decimal amount)
    {
        await using var db = await factory.CreateDbContextAsync();
        var goal = await db.Goals.FirstOrDefaultAsync(g => g.Id == id && g.UserId == userId);
        if (goal is null) return null;
        goal.CurrentAmount = Math.Min(goal.CurrentAmount + amount, goal.TargetAmount);
        await db.SaveChangesAsync();
        return goal;
    }
}

public record GoalInput(
    string    Name,
    decimal   TargetAmount,
    decimal   CurrentAmount,
    DateTime? Deadline,
    string    Color,
    string    Icon,
    string    Notes
);
