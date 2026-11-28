using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Services;

// Structured fields of GET /api/anomalies (backend-api.md section 17), on the production model in SQLite.
// The service reads DateTime.Now, so the data is built relative to "now" and the month is read once.
public sealed class AnomalyDetectionServiceTests : IDisposable
{
    private readonly SqliteDb _db = new();
    private readonly DateTime _now = DateTime.Now;
    private readonly ApplicationUser _alice;
    private readonly ApplicationUser _bob;
    private readonly AnomalyDetectionService _service;

    public AnomalyDetectionServiceTests()
    {
        _alice = _db.AddUser("alice");
        _bob = _db.AddUser("bob");
        _service = new AnomalyDetectionService(_db.Factory);
    }

    public void Dispose() => _db.Dispose();

    private DateTime MonthsAgo(int months, int day = 10) =>
        new DateTime(_now.Year, _now.Month, 1).AddMonths(-months).AddDays(day - 1);

    private void Spend(int userId, int categoryId, int monthsAgo, decimal amount, string description = "Einkauf") =>
        _db.Add(new Transaction
        {
            UserId = userId, CategoryId = categoryId, Amount = amount, Description = description,
            Type = TransactionType.Expense, Date = MonthsAgo(monthsAgo),
        });

    // Four earlier months with a spread (mean 100, deviation about 7) plus the current month.
    private void SpikeHistory(int userId, int categoryId, decimal currentMonth)
    {
        decimal[] history = [90m, 100m, 110m, 100m];
        for (var i = 0; i < history.Length; i++) Spend(userId, categoryId, i + 1, history[i]);
        Spend(userId, categoryId, 0, currentMonth);
    }

    [Fact]
    public async Task A_spike_upwards_carries_the_structured_fields()
    {
        var food = _db.Add(new Category { UserId = _alice.Id, Name = "Lebensmittel" });
        SpikeHistory(_alice.Id, food.Id, 150m);

        var anomaly = Assert.Single(await _service.DetectAsync(_alice.Id));

        Assert.Equal("CategorySpike", anomaly.Type);
        Assert.Equal("category_spike_up", anomaly.Kind);
        Assert.Equal("Lebensmittel", anomaly.CategoryName);
        Assert.Null(anomaly.SubscriptionName);
        Assert.Equal(food.Id, anomaly.CategoryId);
        Assert.Equal(4, anomaly.HistoryMonths);
        Assert.Equal($"{_now.Year:D4}-{_now.Month:D2}", anomaly.Period);
        Assert.Equal(100m, anomaly.OldAmount);
        Assert.Equal(150m, anomaly.NewAmount);
        Assert.Equal(50.0m, anomaly.Percent);
    }

    [Fact]
    public async Task A_spike_downwards_has_a_negative_percent()
    {
        var food = _db.Add(new Category { UserId = _alice.Id, Name = "Lebensmittel" });
        SpikeHistory(_alice.Id, food.Id, 40m);

        var anomaly = Assert.Single(await _service.DetectAsync(_alice.Id));

        Assert.Equal("category_spike_down", anomaly.Kind);
        Assert.Equal(-60.0m, anomaly.Percent);
    }

    [Fact]
    public async Task Percent_has_one_decimal()
    {
        var food = _db.Add(new Category { UserId = _alice.Id, Name = "Lebensmittel" });
        SpikeHistory(_alice.Id, food.Id, 133.33m);

        var anomaly = Assert.Single(await _service.DetectAsync(_alice.Id));

        Assert.Equal(33.3m, anomaly.Percent);
    }

    [Fact]
    public async Task The_German_fallback_texts_are_still_filled()
    {
        var food = _db.Add(new Category { UserId = _alice.Id, Name = "Lebensmittel" });
        SpikeHistory(_alice.Id, food.Id, 150m);

        var anomaly = Assert.Single(await _service.DetectAsync(_alice.Id));

        Assert.Contains("Lebensmittel", anomaly.Title);
        Assert.Contains("letzten 4 Monate", anomaly.Description);
    }

    [Fact]
    public async Task A_subcategory_is_rolled_up_and_reports_the_top_level_category_name()
    {
        var parent = _db.Add(new Category { UserId = _alice.Id, Name = "Freizeit" });
        var child = _db.Add(new Category { UserId = _alice.Id, Name = "Kino", ParentCategoryId = parent.Id });
        SpikeHistory(_alice.Id, child.Id, 150m);

        var anomaly = Assert.Single(await _service.DetectAsync(_alice.Id));

        Assert.Equal("Freizeit", anomaly.CategoryName);
        Assert.Equal(parent.Id, anomaly.CategoryId);
    }

    [Fact]
    public async Task Less_than_four_months_of_history_gives_no_spike()
    {
        var food = _db.Add(new Category { UserId = _alice.Id, Name = "Lebensmittel" });
        foreach (var (months, amount) in new[] { (1, 90m), (2, 100m), (3, 110m) }) Spend(_alice.Id, food.Id, months, amount);
        Spend(_alice.Id, food.Id, 0, 500m);

        Assert.Empty(await _service.DetectAsync(_alice.Id));
    }

    [Fact]
    public async Task A_current_month_close_to_the_average_is_no_spike()
    {
        var food = _db.Add(new Category { UserId = _alice.Id, Name = "Lebensmittel" });
        SpikeHistory(_alice.Id, food.Id, 105m);

        Assert.Empty(await _service.DetectAsync(_alice.Id));
    }

    [Fact]
    public async Task A_constant_history_without_any_variation_is_not_rated()
    {
        var food = _db.Add(new Category { UserId = _alice.Id, Name = "Lebensmittel" });
        for (var i = 1; i <= 4; i++) Spend(_alice.Id, food.Id, i, 100m);
        Spend(_alice.Id, food.Id, 0, 500m);

        Assert.Empty(await _service.DetectAsync(_alice.Id));
    }

    [Fact]
    public async Task Only_the_own_data_of_the_user_counts()
    {
        var aliceFood = _db.Add(new Category { UserId = _alice.Id, Name = "Lebensmittel" });
        SpikeHistory(_alice.Id, aliceFood.Id, 150m);

        Assert.Empty(await _service.DetectAsync(_bob.Id));
    }

    // --- Subscriptions -------------------------------------------------------------------------

    private RecurringTransaction Subscription(int userId, decimal expected, decimal booked, int? categoryId = null)
    {
        var source = _db.Add(new Transaction
        {
            UserId = userId, CategoryId = categoryId, Amount = booked, Description = "STREAMING GMBH",
            Type = TransactionType.Expense, Date = MonthsAgo(0),
        });
        return _db.Add(new RecurringTransaction
        {
            UserId = userId, Description = "Streaming", Amount = expected, CategoryId = categoryId,
            SourceTransactionId = source.Id,
        });
    }

    [Fact]
    public async Task A_price_increase_carries_the_structured_fields()
    {
        var media = _db.Add(new Category { UserId = _alice.Id, Name = "Medien" });
        Subscription(_alice.Id, expected: 10m, booked: 12m, categoryId: media.Id);

        var anomaly = Assert.Single(await _service.DetectAsync(_alice.Id));

        Assert.Equal("SubscriptionPriceIncrease", anomaly.Type);
        Assert.Equal("subscription_price_increase", anomaly.Kind);
        Assert.Equal("Streaming", anomaly.SubscriptionName);
        Assert.Equal("Medien", anomaly.CategoryName);
        Assert.Equal(media.Id, anomaly.CategoryId);
        Assert.Equal(10m, anomaly.OldAmount);
        Assert.Equal(12m, anomaly.NewAmount);
        Assert.Equal(20.0m, anomaly.Percent);
        Assert.Null(anomaly.HistoryMonths);
        Assert.Null(anomaly.Period);
    }

    [Fact]
    public async Task A_subscription_without_a_category_has_no_category_name()
    {
        Subscription(_alice.Id, expected: 10m, booked: 12m, categoryId: null);

        var anomaly = Assert.Single(await _service.DetectAsync(_alice.Id));

        Assert.Null(anomaly.CategoryName);
        Assert.Null(anomaly.CategoryId);
    }

    [Theory]
    [InlineData(10, 10.99, false)]   // below 10 %
    [InlineData(10, 11, true)]       // exactly 10 %
    [InlineData(10, 8, false)]       // cheaper
    public async Task The_price_increase_threshold_is_ten_percent(double expected, double booked, bool anomalous)
    {
        Subscription(_alice.Id, Decimals.FromLiteral(expected), Decimals.FromLiteral(booked));

        var result = await _service.DetectAsync(_alice.Id);

        Assert.Equal(anomalous, result.Count == 1);
    }

    [Fact]
    public async Task A_subscription_with_an_expected_amount_of_zero_is_skipped()
    {
        Subscription(_alice.Id, expected: 0m, booked: 12m);

        Assert.Empty(await _service.DetectAsync(_alice.Id));
    }

    [Fact]
    public async Task An_inactive_subscription_is_skipped()
    {
        var rule = Subscription(_alice.Id, expected: 10m, booked: 12m);
        using (var db = _db.Create())
        {
            db.RecurringTransactions.Single(r => r.Id == rule.Id).IsActive = false;
            db.SaveChanges();
        }

        Assert.Empty(await _service.DetectAsync(_alice.Id));
    }

    [Fact]
    public async Task Another_users_subscription_is_not_reported()
    {
        Subscription(_alice.Id, expected: 10m, booked: 12m);

        Assert.Empty(await _service.DetectAsync(_bob.Id));
    }

    [Fact]
    public async Task Both_kinds_together_are_sorted_by_detection_date_newest_first()
    {
        var food = _db.Add(new Category { UserId = _alice.Id, Name = "Lebensmittel" });
        SpikeHistory(_alice.Id, food.Id, 150m);
        // Booked 20 days before the spike's detection time (which is "now"), so the spike comes first.
        var source = _db.Add(new Transaction
        {
            UserId = _alice.Id, Amount = 12m, Description = "STREAMING GMBH", Type = TransactionType.Expense,
            Date = _now.AddDays(-20),
        });
        _db.Add(new RecurringTransaction { UserId = _alice.Id, Description = "Streaming", Amount = 10m, SourceTransactionId = source.Id });

        var result = await _service.DetectAsync(_alice.Id);

        Assert.Equal(["category_spike_up", "subscription_price_increase"], result.Select(a => a.Kind));
    }
}
