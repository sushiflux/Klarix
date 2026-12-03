using Klarix.Api.Data.Models;
using Klarix.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Tests.Sqlite;

// Amounts are rounded on write like PostgreSQL numeric(p,s) did: to the configured scale, half away from zero; a number with
// too many digits before the point is refused. Properties without a precision stay exact. (Invented amounts only.)
public class DecimalRoundingTests : IDisposable
{
    private readonly SqliteDb _db = new();
    private readonly ApplicationUser _user;

    public DecimalRoundingTests() => _user = _db.AddUser("rounding-user");

    public void Dispose() => _db.Dispose();

    private decimal SaveTransaction(decimal amount)
    {
        var id = _db.Add(new Transaction { UserId = _user.Id, Amount = amount, Description = "Testbuchung" }).Id;
        using var db = _db.Create();
        return db.Transactions.AsNoTracking().Single(t => t.Id == id).Amount;
    }

    [Theory]
    [InlineData("0.005", "0.01")]
    [InlineData("-0.005", "-0.01")]
    [InlineData("2.675", "2.68")]
    [InlineData("2.674", "2.67")]
    [InlineData("-13.135", "-13.14")]
    [InlineData("42", "42")]
    public void An_amount_is_rounded_to_two_places_half_away_from_zero(string written, string expected)
    {
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            SaveTransaction(decimal.Parse(written, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void An_interest_rate_is_rounded_to_three_places()
    {
        var id = _db.Add(new Debt { UserId = _user.Id, Name = "Testkredit", InterestRate = 1.2345m, IntroInterestRate = 0.0005m, OriginalAmount = 1000.555m }).Id;

        using var db = _db.Create();
        var debt = db.Debts.AsNoTracking().Single(d => d.Id == id);
        Assert.Equal(1.235m, debt.InterestRate);
        Assert.Equal(0.001m, debt.IntroInterestRate);
        Assert.Equal(1000.56m, debt.OriginalAmount);
    }

    [Fact]
    public void A_changed_amount_is_rounded_as_well()
    {
        var transaction = _db.Add(new Transaction { UserId = _user.Id, Amount = 1m, Description = "Testbuchung" });
        using (var db = _db.Create())
        {
            var row = db.Transactions.Single(t => t.Id == transaction.Id);
            row.Amount = 7.125m;
            db.SaveChanges();
            Assert.Equal(7.13m, row.Amount);   // the tracked entity carries the stored value, too
        }
        using var check = _db.Create();
        Assert.Equal(7.13m, check.Transactions.AsNoTracking().Single(t => t.Id == transaction.Id).Amount);
    }

    [Fact]
    public void An_amount_that_does_not_fit_is_refused()
    {
        using var db = _db.Create();
        db.Transactions.Add(new Transaction { UserId = _user.Id, Amount = 10_000_000_000_000_000m, Description = "zu groß" });

        var ex = Assert.Throws<DbUpdateException>(() => db.SaveChanges());
        Assert.Equal("Betrag außerhalb des Bereichs numeric(18,2): Transaction.Amount", ex.Message);
        using var check = _db.Create();
        Assert.Equal(0, check.Transactions.Count());
    }

    [Fact]
    public void The_largest_amount_that_fits_is_kept_and_rounding_up_past_it_is_refused()
    {
        Assert.Equal(9_999_999_999_999_999.99m, SaveTransaction(9_999_999_999_999_999.99m));

        using var db = _db.Create();
        db.Transactions.Add(new Transaction { UserId = _user.Id, Amount = 9_999_999_999_999_999.995m, Description = "rundet über die Grenze" });
        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
    }

    [Fact]
    public async Task A_balance_without_precision_stays_exact()
    {
        var id = _db.Add(new Account { UserId = _user.Id, Name = "Testkonto", CurrentBalance = 123.456789m }).Id;

        await using var db = _db.Create();
        Assert.Equal(123.456789m, (await db.Accounts.AsNoTracking().SingleAsync(a => a.Id == id, TestContext.Current.CancellationToken)).CurrentBalance);
    }
}
