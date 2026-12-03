using System.Net;
using Klarix.Api.Data.Models;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Tests.Parity;

// Amounts behave through the real API on SQLite as they did on PostgreSQL numeric(p,s): rounded to the scale on write (half away
// from zero), a number with too many digits before the point is a 500 with an error id, fields without a precision stay exact,
// sums are exact to the cent, and what the validation refuses (more than two decimals) is refused, never silently rounded.
// All amounts are invented.
public sealed class RoundingApiParityTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static decimal P(string value) => ParityPerson.Parse(value);

    // ---------- Transaction update: no field validation of the amount, so the database layer decides ----------

    private static async Task<int> SeedTransactionAsync(ParityPerson person, decimal amount)
    {
        await using var db = await person.Factory.CreateDbContextAsync(Ct);
        var tx = new Transaction { UserId = person.UserId, Amount = amount, Description = "Testbuchung", Type = TransactionType.Expense, Date = new DateTime(2026, 11, 20) };
        db.Transactions.Add(tx);
        await db.SaveChangesAsync(Ct);
        return tx.Id;
    }

    private static Task<HttpResponseMessage> PutAmountAsync(ParityPerson person, int id, string amountLiteral) =>
        person.SendRawJsonAsync(HttpMethod.Put, $"/api/transactions/{id}",
            $$"""{"amount":{{amountLiteral}},"description":"Testbuchung","date":"2026-11-20T00:00:00","type":"Expense","notes":"","categoryId":null,"accountId":null}""");

    private async Task<(decimal Listed, string Stored)> ReadBackAsync(ParityPerson person, int id)
    {
        var list = await person.GetJsonAsync("/api/transactions");
        var listed = list.EnumerateArray().Single(t => t.GetProperty("id").GetInt32() == id).GetProperty("amount").GetDecimal();
        var stored = (string)(await app.ScalarAsync($"SELECT \"Amount\" FROM \"Transactions\" WHERE \"Id\" = {id}"))!;
        return (listed, stored);
    }

    [Theory]
    [InlineData("0.005", "0.01")]
    [InlineData("-0.005", "-0.01")]
    [InlineData("2.675", "2.68")]
    [InlineData("2.674", "2.67")]
    [InlineData("-13.135", "-13.14")]
    [InlineData("1234.5", "1234.5")]
    [InlineData("0.1", "0.1")]
    public async Task A_transaction_amount_sent_with_too_many_decimals_is_stored_rounded_to_cents(string sent, string expected)
    {
        var person = await ParityPerson.CreateAsync(app, "round-tx");
        var id = await SeedTransactionAsync(person, 1m);

        var response = await PutAmountAsync(person, id, sent);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(P(expected), (await response.JsonAsync()).GetProperty("amount").GetDecimal());
        var (listed, stored) = await ReadBackAsync(person, id);
        Assert.Equal(P(expected), listed);
        Assert.Equal(P(expected), P(stored));
    }

    [Fact]
    public async Task The_largest_amount_of_numeric_18_2_is_stored_exactly()
    {
        var person = await ParityPerson.CreateAsync(app, "round-max");
        var id = await SeedTransactionAsync(person, 1m);

        var response = await PutAmountAsync(person, id, "9999999999999999.99");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var (listed, stored) = await ReadBackAsync(person, id);
        Assert.Equal(9999999999999999.99m, listed);
        Assert.Equal(9999999999999999.99m, P(stored));
    }

    [Theory]
    [InlineData("10000000000000000")]
    [InlineData("-10000000000000000")]
    [InlineData("9999999999999999.995")]   // rounds up to 10^16
    public async Task An_amount_with_too_many_digits_before_the_point_is_a_500_with_an_error_id_and_changes_nothing(string sent)
    {
        var person = await ParityPerson.CreateAsync(app, "round-over");
        var id = await SeedTransactionAsync(person, 12.5m);

        var response = await PutAmountAsync(person, id, sent);

        var body = await response.ShouldBeErrorAsync(HttpStatusCode.InternalServerError, ErrorCodes.Internal);
        Assert.DoesNotContain("numeric", body.GetRawText(), StringComparison.OrdinalIgnoreCase);   // no database text in the answer
        var (listed, stored) = await ReadBackAsync(person, id);
        Assert.Equal(12.5m, listed);
        Assert.Equal(12.5m, P(stored));
    }

    // ---------- Recurring transaction: created without field validation of the amount ----------

    [Theory]
    [InlineData("0.005", "0.01")]
    [InlineData("2.675", "2.68")]
    [InlineData("49.9", "49.9")]
    public async Task A_recurring_amount_is_rounded_to_cents_on_creation(string sent, string expected)
    {
        var person = await ParityPerson.CreateAsync(app, "round-rec");

        var created = await person.SendRawJsonAsync(HttpMethod.Post, "/api/recurring-transactions",
            $$"""{"description":"Beispielabo","amount":{{sent}},"type":"Expense","categoryId":null,"accountId":null,"dayOfMonth":5,"endDate":null}""");

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var id = (await created.JsonAsync()).GetProperty("id").GetInt32();
        var listed = (await person.GetJsonAsync("/api/recurring-transactions")).EnumerateArray().Single(r => r.GetProperty("id").GetInt32() == id);
        Assert.Equal(P(expected), listed.GetProperty("amount").GetDecimal());
    }

    // ---------- Goals and loans: valid amounts survive as written, invalid ones are refused (never rounded) ----------

    private static string GoalJson(string name, string target, string current) =>
        $$"""{"name":"{{name}}","targetAmount":{{target}},"currentAmount":{{current}},"deadline":null,"color":"#112233","icon":"savings","notes":""}""";

    [Theory]
    [InlineData("0.10", "0.01")]
    [InlineData("12.50", "12.5")]
    [InlineData("1234567.89", "0.30")]
    [InlineData("999999999999.99", "999999999999.99")]
    public async Task Goal_amounts_come_back_exactly_as_written(string target, string current)
    {
        var person = await ParityPerson.CreateAsync(app, "round-goal");

        var created = await person.SendRawJsonAsync(HttpMethod.Post, "/api/goals", GoalJson("Urlaub", target, current));

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var listed = (await person.GetJsonAsync("/api/goals")).EnumerateArray().Single();
        Assert.Equal(P(target), listed.GetProperty("targetAmount").GetDecimal());
        Assert.Equal(P(current), listed.GetProperty("currentAmount").GetDecimal());
    }

    [Theory]
    [InlineData("100.005", "0")]
    [InlineData("100", "0.001")]
    [InlineData("0.004", "0")]
    public async Task A_goal_amount_with_more_than_two_decimals_is_refused_and_nothing_is_stored(string target, string current)
    {
        var person = await ParityPerson.CreateAsync(app, "round-goalbad");

        var response = await person.SendRawJsonAsync(HttpMethod.Post, "/api/goals", GoalJson("Urlaub", target, current));

        await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Empty((await person.GetJsonAsync("/api/goals")).EnumerateArray());
    }

    [Fact]
    public async Task Ten_deposits_of_ten_cents_make_exactly_one_euro_and_a_deposit_stops_at_the_target()
    {
        var person = await ParityPerson.CreateAsync(app, "round-dep");
        var goalId = (await person.PostOkAsync("/api/goals", new { name = "Fahrrad", targetAmount = 1.05m, currentAmount = 0m, deadline = (string?)null, color = "#112233", icon = "savings", notes = "" }))
            .GetProperty("id").GetInt32();

        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.OK, (await person.PostAsync($"/api/goals/{goalId}/deposit", new { amount = 0.10m })).StatusCode);
        var afterTen = (await person.GetJsonAsync("/api/goals")).EnumerateArray().Single().GetProperty("currentAmount").GetDecimal();
        Assert.Equal(1.00m, afterTen);

        var capped = await person.PostOkAsync($"/api/goals/{goalId}/deposit", new { amount = 5m });
        Assert.Equal(1.05m, capped.GetProperty("currentAmount").GetDecimal());
    }

    private static string DebtJson(string rate, string? introRate = null) =>
        $$"""{"name":"Beispielkredit","originalAmount":1000,"remainingAmount":800,"interestRate":{{rate}},"introInterestRate":{{introRate ?? "null"}},"introMonths":{{(introRate is null ? "null" : "6")}},"monthlyPayment":50,"startDate":"2025-03-01","notes":"","color":"#445566","lenderId":null}""";

    [Theory]
    [InlineData("3.125", "0.5")]
    [InlineData("999.999", "0.001")]
    [InlineData("0", "0")]
    public async Task Interest_rates_with_three_decimals_come_back_exactly(string rate, string intro)
    {
        var person = await ParityPerson.CreateAsync(app, "round-rate");

        var created = await person.SendRawJsonAsync(HttpMethod.Post, "/api/debts", DebtJson(rate, intro));

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var listed = (await person.GetJsonAsync("/api/debts")).EnumerateArray().Single();
        Assert.Equal(P(rate), listed.GetProperty("interestRate").GetDecimal());
        Assert.Equal(P(intro), listed.GetProperty("introInterestRate").GetDecimal());
    }

    [Theory]
    [InlineData("1.2345")]
    [InlineData("1000")]   // above 999.999
    public async Task An_interest_rate_the_validation_refuses_is_refused_not_rounded(string rate)
    {
        var person = await ParityPerson.CreateAsync(app, "round-ratebad");

        var response = await person.SendRawJsonAsync(HttpMethod.Post, "/api/debts", DebtJson(rate));

        await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Empty((await person.GetJsonAsync("/api/debts")).EnumerateArray());
    }

    // ---------- Budget: the largest value of numeric(18,2) ----------

    [Fact]
    public async Task A_planned_budget_amount_up_to_the_numeric_limit_is_kept_exactly_and_more_is_refused()
    {
        var person = await ParityPerson.CreateAsync(app, "round-budget");
        var categoryId = (await person.PostOkAsync("/api/categories", new { name = "Beispielkategorie", color = "#336699", icon = "receipt" })).GetProperty("id").GetInt32();

        var tooMuch = await person.SendRawJsonAsync(HttpMethod.Put, "/api/budgets",
            $$"""{"categoryId":{{categoryId}},"plannedAmount":10000000000000000,"month":11,"year":2026}""");
        await tooMuch.ShouldBeErrorAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        var max = await person.SendRawJsonAsync(HttpMethod.Put, "/api/budgets",
            $$"""{"categoryId":{{categoryId}},"plannedAmount":9999999999999999.99,"month":11,"year":2026}""");
        Assert.Equal(HttpStatusCode.NoContent, max.StatusCode);

        var budget = (await person.GetJsonAsync("/api/budgets?month=11&year=2026")).EnumerateArray().Single();
        Assert.Equal(9999999999999999.99m, budget.GetProperty("plannedAmount").GetDecimal());
    }

    // ---------- A balance has no precision: it stays exact ----------

    [Fact]
    public async Task An_account_balance_without_precision_keeps_all_its_decimals()
    {
        var person = await ParityPerson.CreateAsync(app, "round-acc");

        var created = await person.SendRawJsonAsync(HttpMethod.Post, "/api/accounts",
            """{"name":"Girokonto","type":"Girokonto","color":"#336699","isDefault":false,"currentBalance":123456.789012}""");

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var listed = (await person.GetJsonAsync("/api/accounts")).EnumerateArray().Single().GetProperty("account");
        Assert.Equal(123456.789012m, listed.GetProperty("currentBalance").GetDecimal());
    }

    // ---------- Sums are exact to the cent ----------

    [Fact]
    public async Task Balances_and_dashboard_totals_add_up_exactly_to_the_cent()
    {
        var person = await ParityPerson.CreateAsync(app, "round-sum");
        var accountId = (await person.PostOkAsync("/api/accounts", new { name = "Girokonto", type = "Girokonto", color = "#336699", isDefault = false, currentBalance = 0 }))
            .GetProperty("id").GetInt32();
        await using (var db = await person.Factory.CreateDbContextAsync(Ct))
        {
            var today = DateTime.Today;
            // A binary floating-point sum of a thousand times 0.10 is 99.9999999999986: the exact sum must be 100.00.
            for (var i = 0; i < 1000; i++)
                db.Transactions.Add(new Transaction { UserId = person.UserId, AccountId = accountId, Amount = 0.10m, Description = "Einnahme", Type = TransactionType.Income, Date = today });
            for (var i = 0; i < 300; i++)
                db.Transactions.Add(new Transaction { UserId = person.UserId, AccountId = accountId, Amount = 0.07m, Description = "Ausgabe", Type = TransactionType.Expense, Date = today });
            await db.SaveChangesAsync(Ct);
        }

        var account = (await person.GetJsonAsync("/api/accounts")).EnumerateArray().Single();
        Assert.Equal(79.00m, account.GetProperty("balance").GetDecimal());

        var dashboard = await person.GetJsonAsync($"/api/dashboard?accountId={accountId}");
        Assert.Equal(79.00m, dashboard.GetProperty("balance").GetDecimal());
        Assert.Equal(100.00m, dashboard.GetProperty("income").GetDecimal());
        Assert.Equal(21.00m, dashboard.GetProperty("expenses").GetDecimal());
    }
}
