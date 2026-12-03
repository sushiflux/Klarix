using System.Net;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using libfintx.Swift;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Klarix.Api.Tests.Parity;

// The bank reconciliation (BankSyncService.ReconcileTransactionsAsync, the part of a sync that writes) on one SQLite file while
// other accounts sync at the same moment and the API is read and written: every sync commits completely or not at all, nothing
// fails with "database is locked", rows are neither lost nor doubled, a pending item that becomes booked keeps its row, and the
// displayed balance rule holds for every account. Fake FinTS results; all names, amounts and dates are invented.
public sealed class BankSyncLoadParityTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const int Accounts = 5;
    private const int BookedPerSync = 300;
    private const int PendingPerSync = 40;
    private static readonly DateTime Day = new(2026, 11, 20);

    private readonly DefaultApp _app = new();
    private readonly List<(ParityPerson Person, int AccountId)> _accounts = [];

    public ValueTask InitializeAsync() => _app.InitializeAsync();
    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private IDbContextFactory<AppDbContext> Factory => _app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();

    private async Task SeedAccountsAsync()
    {
        for (var i = 0; i < Accounts; i++)
        {
            var person = await ParityPerson.CreateAsync(_app, "banksync");
            var accountId = (await person.PostOkAsync("/api/accounts", new { name = "Girokonto", type = "Girokonto", color = "#336699", isDefault = false, currentBalance = 0 }))
                .GetProperty("id").GetInt32();
            _accounts.Add((person, accountId));
        }
    }

    private static SwiftTransaction Item(string partner, int n) => new()
    {
        ValueDate = Day.AddDays(n % 20),
        Amount = -(1 + n % 37) * 1.13m,
        PartnerName = partner,
        SVWZ = "Einkauf",
    };

    private static List<SwiftTransaction> Items(string prefix, int from, int count) =>
        [.. Enumerable.Range(from, count).Select(n => Item($"{prefix} {n:D3}", n))];

    private static SwiftStatement Booked(decimal endBalance, List<SwiftTransaction> items) =>
        new() { Pending = false, EndBalance = endBalance, EndDate = Day, SwiftTransactions = items };

    private static SwiftStatement Pending(List<SwiftTransaction> items) => new() { Pending = true, SwiftTransactions = items };

    // One sync of one account in its own scope and context, like SyncAsync does: reconcile, then one save.
    private async Task<BankSyncService.ReconcileResult> SyncAsync(int userId, int accountId, SwiftStatement[] booked, SwiftStatement[] pending, decimal bankBalance)
    {
        using var scope = _app.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<BankSyncService>();
        await using var db = await Factory.CreateDbContextAsync(Ct);
        var result = await service.ReconcileTransactionsAsync(db, accountId, userId, [], null, connectionId: 1, bcaId: 1, booked, pending, bankBalance, null, null);
        await db.SaveChangesAsync(Ct);
        return result;
    }

    // All accounts sync at the same time while one user per account reads their list over and over and another one writes goals.
    // Returns the number of transactions every read saw (per account), and the answers of the readers and the writer.
    private async Task<(List<int>[] Seen, List<HttpStatusCode> Statuses)> SyncAllUnderLoadAsync(Func<int, Task<BankSyncService.ReconcileResult>> sync)
    {
        var noise = await ParityPerson.CreateAsync(_app, "banknoise");
        var syncs = Task.WhenAll(_accounts.Select((_, i) => Task.Run(() => sync(i), Ct)));
        var statuses = new List<HttpStatusCode>();
        var seen = _accounts.Select(_ => new List<int>()).ToArray();

        async Task ReadAsync(int i)
        {
            do
            {
                using var client = _accounts[i].Person.Client();
                var response = await client.GetAsync("/api/transactions", Ct);
                lock (statuses) statuses.Add(response.StatusCode);
                if (response.StatusCode == HttpStatusCode.OK) seen[i].Add((await response.JsonAsync()).GetArrayLength());   // one reader per account
            }
            while (!syncs.IsCompleted);
        }

        async Task WriteAsync()
        {
            var n = 0;
            do
            {
                var response = await noise.PostAsync("/api/goals", new { name = $"Ziel {n++}", targetAmount = 100m, currentAmount = 0m, deadline = (string?)null, color = "#112233", icon = "savings", notes = "" });
                lock (statuses) statuses.Add(response.StatusCode);
            }
            while (!syncs.IsCompleted && n < 200);
        }

        await Task.WhenAll([syncs, WriteAsync(), .. _accounts.Select((_, i) => ReadAsync(i))]);
        return (seen, statuses);
    }

    private async Task AssertAccountAsync(int userId, int accountId, int booked, int pending, decimal bankBalance)
    {
        await using var db = await Factory.CreateDbContextAsync(Ct);
        var rows = await db.Transactions.AsNoTracking().Where(t => t.AccountId == accountId).ToListAsync(Ct);
        Assert.Equal(booked, rows.Count(t => !t.IsPending));
        Assert.Equal(pending, rows.Count(t => t.IsPending));
        Assert.All(rows, t => Assert.Equal(userId, t.UserId));
        // No item twice: description, date and amount identify one bank line here.
        Assert.Equal(rows.Count, rows.Select(t => (t.Description, t.Date, t.Amount)).Distinct().Count());
        var account = await db.Accounts.AsNoTracking().SingleAsync(a => a.Id == accountId, Ct);
        var sum = rows.Sum(t => t.Type == TransactionType.Income ? t.Amount : -t.Amount);
        Assert.Equal(bankBalance, account.CurrentBalance + sum);
    }

    [Fact]
    public async Task Several_accounts_syncing_at_once_while_the_api_is_used_commit_completely_and_without_errors()
    {
        await SeedAccountsAsync();

        // Round 1: 300 booked and 40 pending items per account.
        var (seen1, statuses1) = await SyncAllUnderLoadAsync(i => SyncAsync(_accounts[i].Person.UserId, _accounts[i].AccountId,
            [Booked(1000m, Items("Beispielladen", 0, BookedPerSync))], [Pending(Items("Vorgemerkt", 0, PendingPerSync))], 1000m));

        Assert.All(statuses1, s => Assert.Equal(HttpStatusCode.OK, s));
        for (var i = 0; i < Accounts; i++)
        {
            // A reader sees the account either before the sync or after it, never half of it.
            Assert.All(seen1[i], count => Assert.Contains(count, new[] { 0, BookedPerSync + PendingPerSync }));
            await AssertAccountAsync(_accounts[i].Person.UserId, _accounts[i].AccountId, BookedPerSync, PendingPerSync, 1000m);
        }
        var idsBefore = new Dictionary<int, HashSet<int>>();
        foreach (var (person, accountId) in _accounts)
        {
            await using var db = await Factory.CreateDbContextAsync(Ct);
            idsBefore[accountId] = [.. await db.Transactions.Where(t => t.AccountId == accountId && t.IsPending).Select(t => t.Id).ToListAsync(Ct)];
        }

        // Round 2: the 40 pending items are now booked (same date, amount and text), 10 new pending items appear.
        var (seen2, statuses2) = await SyncAllUnderLoadAsync(i => SyncAsync(_accounts[i].Person.UserId, _accounts[i].AccountId,
            [Booked(900m, [.. Items("Beispielladen", 0, BookedPerSync), .. Items("Vorgemerkt", 0, PendingPerSync)])],
            [Pending(Items("Neu vorgemerkt", 0, 10))], 900m));

        Assert.All(statuses2, s => Assert.Equal(HttpStatusCode.OK, s));
        for (var i = 0; i < Accounts; i++)
        {
            Assert.All(seen2[i], count => Assert.Contains(count, new[] { BookedPerSync + PendingPerSync, BookedPerSync + PendingPerSync + 10 }));
            await AssertAccountAsync(_accounts[i].Person.UserId, _accounts[i].AccountId, BookedPerSync + PendingPerSync, 10, 900m);
            // The pending rows of round 1 were converted in place: same ids, now booked.
            await using var db = await Factory.CreateDbContextAsync(Ct);
            var converted = await db.Transactions.Where(t => idsBefore[_accounts[i].AccountId].Contains(t.Id)).ToListAsync(Ct);
            Assert.Equal(PendingPerSync, converted.Count);
            Assert.All(converted, t => Assert.False(t.IsPending));
        }

        // Round 3: the same answer again changes nothing.
        var imported = await Task.WhenAll(_accounts.Select((a, i) => Task.Run(() => SyncAsync(a.Person.UserId, a.AccountId,
            [Booked(900m, [.. Items("Beispielladen", 0, BookedPerSync), .. Items("Vorgemerkt", 0, PendingPerSync)])],
            [Pending(Items("Neu vorgemerkt", 0, 10))], 900m), Ct)));
        Assert.All(imported, r => Assert.Equal(0, r.Imported));
        for (var i = 0; i < Accounts; i++)
            await AssertAccountAsync(_accounts[i].Person.UserId, _accounts[i].AccountId, BookedPerSync + PendingPerSync, 10, 900m);
    }

    [Fact]
    public async Task A_sync_of_one_account_does_not_touch_the_rows_or_balance_of_another_account_of_the_same_user()
    {
        var person = await ParityPerson.CreateAsync(_app, "banktwo");
        var first = (await person.PostOkAsync("/api/accounts", new { name = "Girokonto", type = "Girokonto", color = "#336699", isDefault = false, currentBalance = 0 })).GetProperty("id").GetInt32();
        var second = (await person.PostOkAsync("/api/accounts", new { name = "Tagesgeld", type = "Girokonto", color = "#336699", isDefault = false, currentBalance = 0 })).GetProperty("id").GetInt32();

        await Task.WhenAll(
            Task.Run(() => SyncAsync(person.UserId, first, [Booked(500m, Items("Beispielladen", 0, 50))], [], 500m), Ct),
            Task.Run(() => SyncAsync(person.UserId, second, [Booked(700m, Items("Beispielladen", 0, 80))], [], 700m), Ct));

        await AssertAccountAsync(person.UserId, first, 50, 0, 500m);
        await AssertAccountAsync(person.UserId, second, 80, 0, 700m);
    }
}
