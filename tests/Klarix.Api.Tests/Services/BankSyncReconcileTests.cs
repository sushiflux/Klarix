using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using libfintx.Swift;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Klarix.Api.Tests.Services;

// BankSyncService.ReconcileTransactionsAsync with fake FinTS results (MT940 = booked, MT942 = pending)
// on the real PostgreSQL model. All names, amounts and dates are made up.
public sealed class BankSyncReconcileTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTime Day = new(2026, 11, 20);

    private readonly DefaultApp _app = new();
    private int _userId;
    private int _accountId;

    public ValueTask InitializeAsync() => _app.InitializeAsync();
    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private IDbContextFactory<AppDbContext> Factory => _app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();

    private async Task SeedAsync()
    {
        await using var db = await Factory.CreateDbContextAsync(Ct);
        var user = new ApplicationUser { Username = "sync-user", NormalizedUsername = "SYNC-USER", DisplayName = "Sync", PasswordHash = "x" };
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        var account = new Account { UserId = user.Id, Name = "Girokonto", Type = AccountType.Girokonto };
        db.Accounts.Add(account);
        await db.SaveChangesAsync(Ct);
        _userId = user.Id;
        _accountId = account.Id;
    }

    // Item with the same date, amount and text, as the bank reports it in MT942 and later in MT940.
    private static SwiftTransaction Item(decimal amount = -12.34m, string partner = "Beispielladen", string? eref = null) => new()
    {
        ValueDate = Day,
        Amount = amount,
        PartnerName = partner,
        SVWZ = "Einkauf",
        EREF = eref!,
    };

    private static SwiftStatement Booked(decimal endBalance, params SwiftTransaction[] items) => new()
    {
        Pending = false,
        EndBalance = endBalance,
        EndDate = Day,
        SwiftTransactions = [.. items],
    };

    private static SwiftStatement Pending(params SwiftTransaction[] items) => new()
    {
        Pending = true,
        SwiftTransactions = [.. items],
    };

    // One sync of the account: reconcile and save in a fresh context, like SyncAsync does.
    private async Task<BankSyncService.ReconcileResult> SyncAsync(SwiftStatement[] booked, SwiftStatement[] pending, decimal bankBalance)
    {
        using var scope = _app.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<BankSyncService>();
        await using var db = await Factory.CreateDbContextAsync(Ct);
        var result = await service.ReconcileTransactionsAsync(
            db, _accountId, _userId, [], null, connectionId: 1, bcaId: 1, booked, pending, bankBalance, null, null);
        await db.SaveChangesAsync(Ct);
        return result;
    }

    private async Task<List<Transaction>> RowsAsync()
    {
        await using var db = await Factory.CreateDbContextAsync(Ct);
        return await db.Transactions.AsNoTracking().Where(t => t.AccountId == _accountId).OrderBy(t => t.Id).ToListAsync(Ct);
    }

    // The documented display rule: with a synced bank balance the offset must make
    // CurrentBalance + sum of the stored rows equal that balance.
    private async Task AssertDisplayedBalanceAsync(decimal bankBalance)
    {
        await using var db = await Factory.CreateDbContextAsync(Ct);
        var account = await db.Accounts.AsNoTracking().SingleAsync(a => a.Id == _accountId, Ct);
        var rows = await db.Transactions.AsNoTracking().Where(t => t.AccountId == _accountId).ToListAsync(Ct);
        var sum = rows.Sum(t => t.Type == TransactionType.Income ? t.Amount : -t.Amount);
        Assert.Equal(bankBalance, account.CurrentBalance + sum);
    }

    [Fact]
    public async Task A_pending_item_that_is_later_reported_only_as_booked_becomes_one_booked_row()
    {
        PgTest.Require();
        await SeedAsync();

        await SyncAsync([], [Pending(Item())], 1000m);
        var first = Assert.Single(await RowsAsync());
        Assert.True(first.IsPending);
        Assert.True(first.IsBankSynced);
        await AssertDisplayedBalanceAsync(1000m);   // the new pending row is part of the stored sum and is offset

        var result = await SyncAsync([Booked(987.66m, Item(eref: "E2E-1"))], [], 987.66m);

        var row = Assert.Single(await RowsAsync());
        Assert.False(row.IsPending);
        Assert.True(row.IsBankSynced);
        Assert.Equal(first.Id, row.Id);                 // converted in place, not deleted and recreated
        Assert.Equal("E2E-1", row.EndToEndReference);   // references are back-filled
        Assert.Equal(0, result.Imported);               // no new booking was created
        await AssertDisplayedBalanceAsync(987.66m);
    }

    [Fact]
    public async Task An_item_reported_as_booked_and_still_as_pending_in_the_same_sync_is_one_booked_row()
    {
        PgTest.Require();
        await SeedAsync();
        await SyncAsync([], [Pending(Item())], 1000m);

        var result = await SyncAsync([Booked(987.66m, Item())], [Pending(Item())], 987.66m);

        var row = Assert.Single(await RowsAsync());
        Assert.False(row.IsPending);
        Assert.Equal(0m, result.PendingAmount);   // the pending line is accounted for by the booked one
        await AssertDisplayedBalanceAsync(987.66m);
    }

    [Fact]
    public async Task A_pending_item_the_bank_no_longer_reports_and_did_not_book_is_deleted()
    {
        PgTest.Require();
        await SeedAsync();
        await SyncAsync([], [Pending(Item())], 1000m);
        Assert.Single(await RowsAsync());

        await SyncAsync([Booked(1000m)], [], 1000m);

        Assert.Empty(await RowsAsync());
        await AssertDisplayedBalanceAsync(1000m);
    }

    [Fact]
    public async Task A_pending_item_that_stays_pending_is_kept_once()
    {
        PgTest.Require();
        await SeedAsync();
        await SyncAsync([], [Pending(Item())], 1000m);
        var first = Assert.Single(await RowsAsync());

        await SyncAsync([Booked(1000m)], [Pending(Item())], 1000m);

        var row = Assert.Single(await RowsAsync());
        Assert.Equal(first.Id, row.Id);
        Assert.True(row.IsPending);
        await AssertDisplayedBalanceAsync(1000m);
    }

    [Fact]
    public async Task A_new_booked_item_without_a_stored_row_is_added()
    {
        PgTest.Require();
        await SeedAsync();

        var result = await SyncAsync([Booked(987.66m, Item())], [], 987.66m);

        var row = Assert.Single(await RowsAsync());
        Assert.False(row.IsPending);
        Assert.Equal(1, result.Imported);
        await AssertDisplayedBalanceAsync(987.66m);
    }

    [Fact]
    public async Task Two_identical_pending_items_that_are_both_booked_stay_two_booked_rows()
    {
        PgTest.Require();
        await SeedAsync();
        await SyncAsync([], [Pending(Item(), Item())], 1000m);
        Assert.Equal(2, (await RowsAsync()).Count);

        await SyncAsync([Booked(975.32m, Item(), Item())], [], 975.32m);

        var rows = await RowsAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.False(r.IsPending));
        await AssertDisplayedBalanceAsync(975.32m);
    }

    [Fact]
    public async Task Of_two_identical_pending_items_one_booked_and_one_still_pending_both_survive()
    {
        PgTest.Require();
        await SeedAsync();
        await SyncAsync([], [Pending(Item(), Item())], 1000m);

        await SyncAsync([Booked(987.66m, Item())], [Pending(Item())], 987.66m);

        var rows = await RowsAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal(1, rows.Count(r => r.IsPending));
        Assert.Equal(1, rows.Count(r => !r.IsPending));
        await AssertDisplayedBalanceAsync(987.66m);
    }

    // ---------- closing balance of the booked statements ----------

    [Fact]
    public void A_closing_balance_of_exactly_zero_is_a_balance()
    {
        Assert.Equal(0m, BankSyncService.ClosingBalance([Booked(0m)]));
    }

    [Fact]
    public void A_statement_without_a_closing_balance_field_has_no_balance()
    {
        // The parser yields a cut-off statement with EndDate = default and EndBalance only derived from the lines.
        var cutOff = new SwiftStatement { EndBalance = 0m, SwiftTransactions = [Item()] };
        Assert.Null(BankSyncService.ClosingBalance([cutOff]));
        Assert.Null(BankSyncService.ClosingBalance([]));
    }

    [Fact]
    public void The_newest_statement_with_a_closing_balance_wins()
    {
        var older = Booked(10m);
        older.EndDate = Day.AddDays(-3);
        var newer = Booked(0m);
        var cutOff = new SwiftStatement { EndBalance = 55m };

        Assert.Equal(0m, BankSyncService.ClosingBalance([older, newer, cutOff]));
    }
}
