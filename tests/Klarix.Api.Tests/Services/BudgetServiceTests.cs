using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Services;

// The actual spending of a budget can be limited to the bookings of one account (account selection on the budget page).
public sealed class BudgetServiceTests : IDisposable
{
    private readonly SqliteDb _db = new();
    private readonly BudgetService _svc;
    private readonly ApplicationUser _alice;
    private readonly Account _giro;
    private readonly Account _spar;
    private readonly Category _food;
    private readonly Category _games;
    private readonly Category _steam;

    public BudgetServiceTests()
    {
        _svc = new BudgetService(_db.Factory);
        _alice = _db.AddUser("alice");
        _giro = _db.Add(new Account { UserId = _alice.Id, Name = "Giro" });
        _spar = _db.Add(new Account { UserId = _alice.Id, Name = "Spar" });
        _food = _db.Add(new Category { UserId = _alice.Id, Name = "Food" });
        _games = _db.Add(new Category { UserId = _alice.Id, Name = "Games" });
        _steam = _db.Add(new Category { UserId = _alice.Id, Name = "Steam", ParentCategoryId = _games.Id });

        Spend(_giro, _food, 40m);
        Spend(_spar, _food, 10m);
        Spend(_giro, _steam, 15m);   // a subcategory counts for its main category
        Spend(_spar, _steam, 5m);
        // not an expense of the month: an income, and an expense one month earlier
        _db.Add(new Transaction { UserId = _alice.Id, AccountId = _giro.Id, CategoryId = _food.Id, Type = TransactionType.Income, Amount = 999m, Date = new DateTime(2026, 5, 3) });
        _db.Add(new Transaction { UserId = _alice.Id, AccountId = _giro.Id, CategoryId = _food.Id, Type = TransactionType.Expense, Amount = 77m, Date = new DateTime(2026, 4, 28) });
        // a booking without an account only counts for "all accounts"
        _db.Add(new Transaction { UserId = _alice.Id, AccountId = null, CategoryId = _food.Id, Type = TransactionType.Expense, Amount = 2m, Date = new DateTime(2026, 5, 9) });
    }

    private void Spend(Account account, Category category, decimal amount) =>
        _db.Add(new Transaction
        {
            UserId = _alice.Id, AccountId = account.Id, CategoryId = category.Id,
            Type = TransactionType.Expense, Amount = amount, Date = new DateTime(2026, 5, 12),
        });

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Without_an_account_all_bookings_of_the_month_count()
    {
        var spending = await _svc.GetActualSpendingAsync(_alice.Id, 5, 2026);
        Assert.Equal(52m, spending[_food.Id]);
        Assert.Equal(20m, spending[_games.Id]);
    }

    [Fact]
    public async Task With_an_account_only_its_bookings_count()
    {
        var giro = await _svc.GetActualSpendingAsync(_alice.Id, 5, 2026, _giro.Id);
        Assert.Equal(40m, giro[_food.Id]);
        Assert.Equal(15m, giro[_games.Id]);

        var spar = await _svc.GetActualSpendingAsync(_alice.Id, 5, 2026, _spar.Id);
        Assert.Equal(10m, spar[_food.Id]);
        Assert.Equal(5m, spar[_games.Id]);
    }

    [Fact]
    public async Task Someone_elses_or_an_unknown_account_matches_nothing()
    {
        var bob = _db.AddUser("bob");
        var bobGiro = _db.Add(new Account { UserId = bob.Id, Name = "Bob Giro" });
        _db.Add(new Transaction { UserId = bob.Id, AccountId = bobGiro.Id, CategoryId = _food.Id, Type = TransactionType.Expense, Amount = 500m, Date = new DateTime(2026, 5, 12) });

        Assert.Empty(await _svc.GetActualSpendingAsync(_alice.Id, 5, 2026, bobGiro.Id));
        Assert.Empty(await _svc.GetActualSpendingAsync(_alice.Id, 5, 2026, 999_999));
    }
}
