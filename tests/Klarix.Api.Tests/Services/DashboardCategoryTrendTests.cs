using System.Globalization;
using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Klarix.Api.Tests.Services;

// Spending per category over time (categoryTrend of the dashboard) and its agreement with the totals per category.
// The clock is pinned to 15 January 2027, noon, so the periods cross the change of year. All data is invented.
public sealed class DashboardCategoryTrendTests : IDisposable
{
    private static readonly DateTime Now = new(2027, 1, 15, 12, 0, 0);

    private readonly SqliteDb _db = new();
    private readonly DashboardService _svc;
    private readonly ApplicationUser _alice;
    private readonly Account _giro;
    private readonly Account _spar;
    private readonly Category _food;
    private readonly Category _games;
    private readonly Category _steam;

    public DashboardCategoryTrendTests()
    {
        // The local time zone of FakeTimeProvider is UTC, so the service sees exactly "Now".
        _svc = new DashboardService(_db.Factory, new FakeTimeProvider(new DateTimeOffset(Now, TimeSpan.Zero)));
        _alice = _db.AddUser("alice");
        _giro = _db.Add(new Account { UserId = _alice.Id, Name = "Giro" });
        _spar = _db.Add(new Account { UserId = _alice.Id, Name = "Spar" });
        _food = _db.Add(new Category { UserId = _alice.Id, Name = "Food", Color = "#111111" });
        _games = _db.Add(new Category { UserId = _alice.Id, Name = "Games", Color = "#222222" });
        _steam = _db.Add(new Category { UserId = _alice.Id, Name = "Steam", Color = "#333333", ParentCategoryId = _games.Id });
    }

    public void Dispose() => _db.Dispose();

    private void Book(Category? category, decimal amount, DateTime date,
        Account? account = null, TransactionType type = TransactionType.Expense) =>
        _db.Add(new Transaction
        {
            UserId = _alice.Id, AccountId = (account ?? _giro).Id, CategoryId = category?.Id,
            Type = type, Amount = amount, Date = date,
        });

    private static DateTime Day(int year, int month, int day) => new(year, month, day);

    // Month names come from the culture data of the machine ("Sep" or "Sept", ...), so they are not spelled out here.
    private static IEnumerable<string> MonthLabels(params (int Year, int Month)[] months) =>
        months.Select(m => Day(m.Year, m.Month, 1).ToString("MMM", CultureInfo.GetCultureInfo("de-DE")));

    private static CategoryTrendSeries Series(CategorySpendingResult result, Category category) =>
        result.Trend.Series.Single(s => s.Id == category.Id);

    private static void AssertSameSum(CategorySpendingResult result) =>
        Assert.Equal(result.Categories.Sum(c => c.Amount), result.Trend.Series.Sum(s => s.Amounts.Sum()));

    [Fact]
    public async Task A_sub_category_and_its_main_category_are_separate_series()
    {
        Book(_games, 10m, Day(2027, 1, 3));
        Book(_steam, 25m, Day(2027, 1, 4));

        var result = await _svc.GetCategorySpendingAsync(_alice.Id, 1);

        Assert.Equal(["Steam", "Games"], result.Trend.Series.Select(s => s.Name));
        var steam = Series(result, _steam);
        Assert.Equal((_games.Id, "Games", "#333333"), (steam.ParentId, steam.ParentName, steam.Color));
        Assert.Equal([25m], steam.Amounts);
        var games = Series(result, _games);
        Assert.Null(games.ParentId);
        Assert.Null(games.ParentName);
        Assert.Equal([10m], games.Amounts);
        // The totals per category still roll the sub-category up.
        Assert.Equal(35m, Assert.Single(result.Categories).Amount);
        AssertSameSum(result);
    }

    [Fact]
    public async Task Series_are_sorted_by_total_and_equal_totals_by_id()
    {
        // Booked in reverse id order, so the order cannot come from the order of the bookings.
        Book(_steam, 20m, Day(2027, 1, 2));
        Book(_games, 20m, Day(2027, 1, 3));
        Book(_food, 5m, Day(2026, 12, 3));
        Book(_food, 30m, Day(2027, 1, 3));

        var result = await _svc.GetCategorySpendingAsync(_alice.Id, 2);

        Assert.Equal([_food.Id, _games.Id, _steam.Id], result.Trend.Series.Select(s => s.Id));
    }

    [Fact]
    public async Task Months_without_bookings_are_zero_across_the_change_of_year()
    {
        Book(_food, 1m, Day(2026, 10, 31));
        Book(_food, 2m, Day(2026, 12, 31).AddHours(23).AddMinutes(59));
        Book(_food, 4m, Day(2027, 1, 1));
        Book(_games, 8m, Day(2026, 8, 1));       // first day of the period
        Book(_games, 16m, Day(2026, 7, 31).AddHours(23));   // one hour before it

        var result = await _svc.GetCategorySpendingAsync(_alice.Id, 6);

        Assert.Equal(MonthLabels((2026, 8), (2026, 9), (2026, 10), (2026, 11), (2026, 12), (2027, 1)), result.Trend.Labels);
        Assert.Equal([0m, 0m, 1m, 0m, 2m, 4m], Series(result, _food).Amounts);
        Assert.Equal([8m, 0m, 0m, 0m, 0m, 0m], Series(result, _games).Amounts);
        AssertSameSum(result);
    }

    [Fact]
    public async Task Bookings_dated_after_now_are_left_out_of_both_category_views_but_stay_in_the_trend()
    {
        Book(_food, 1m, Now);                       // exactly now
        Book(_food, 2m, Now.AddMinutes(1));         // later today
        Book(_food, 4m, Day(2027, 1, 31));          // end of the current month
        Book(_food, 8m, Day(2027, 2, 1));           // next month

        var result = await _svc.GetCategorySpendingAsync(_alice.Id, 1);
        var trend = await _svc.GetMonthTrendAsync(_alice.Id, 1);

        Assert.Equal([1m], Series(result, _food).Amounts);
        AssertSameSum(result);
        // Unchanged behaviour of "trend": the whole current month counts, including what is dated ahead.
        Assert.Equal(7m, Assert.Single(trend).Expenses);
    }

    [Fact]
    public async Task A_custom_range_has_the_sections_of_the_trend()
    {
        Book(_food, 1m, Day(2026, 11, 30));                  // day before
        Book(_food, 2m, Day(2026, 12, 1));                   // first day
        Book(_food, 4m, Day(2026, 12, 8).AddHours(18));      // last day of the first section
        Book(_steam, 8m, Day(2026, 12, 9));                  // first day of the second section
        Book(_food, 16m, Day(2027, 1, 31));                  // last day, dated ahead
        Book(_food, 32m, Day(2027, 1, 31).AddHours(1));      // after "to" (a date without time means midnight)
        var (from, to) = (Day(2026, 12, 1), Day(2027, 1, 31));

        var result = await _svc.GetCategorySpendingAsync(_alice.Id, 1, null, from, to);
        var trend = await _svc.GetMonthTrendAsync(_alice.Id, 1, null, from, to);

        Assert.Equal(8, result.Trend.Labels.Count);
        Assert.Equal(trend.Select(t => t.Label), result.Trend.Labels);
        Assert.Equal("01.12–08.12", result.Trend.Labels[0]);
        Assert.Equal("26.01–31.01", result.Trend.Labels[^1]);
        Assert.Equal([6m, 0m, 0m, 0m, 0m, 0m, 0m, 16m], Series(result, _food).Amounts);
        Assert.Equal([0m, 8m, 0m, 0m, 0m, 0m, 0m, 0m], Series(result, _steam).Amounts);
        Assert.Equal(trend.Select(t => t.Expenses), Enumerable.Range(0, 8).Select(i => result.Trend.Series.Sum(s => s.Amounts[i])));
        AssertSameSum(result);
    }

    [Fact]
    public async Task A_range_with_times_of_day_counts_the_same_bookings_in_both_category_views()
    {
        Book(_food, 1m, Day(2027, 1, 2).AddHours(8));    // before "from" on its day
        Book(_food, 2m, Day(2027, 1, 2).AddHours(12));
        Book(_food, 4m, Day(2027, 1, 4).AddHours(12));
        Book(_food, 8m, Day(2027, 1, 4).AddHours(20));   // after "to" on its day

        var result = await _svc.GetCategorySpendingAsync(_alice.Id, 1, null,
            Day(2027, 1, 2).AddHours(10), Day(2027, 1, 4).AddHours(18));

        Assert.Equal(["02.01", "03.01", "04.01"], result.Trend.Labels);
        Assert.Equal([2m, 0m, 4m], Series(result, _food).Amounts);
        AssertSameSum(result);
    }

    [Fact]
    public async Task With_only_one_end_of_a_range_every_counted_booking_still_has_a_bucket()
    {
        Book(_food, 1m, Day(2025, 3, 10));       // long before the preset period
        Book(_food, 2m, Day(2027, 1, 10));
        Book(_food, 4m, Day(2027, 4, 10));       // dated ahead

        var onlyFrom = await _svc.GetCategorySpendingAsync(_alice.Id, 1, null, from: Day(2025, 1, 1));
        var onlyTo = await _svc.GetCategorySpendingAsync(_alice.Id, 1, null, to: Day(2027, 4, 30));

        Assert.Equal(3m, Series(onlyFrom, _food).Amounts.Sum());
        Assert.Equal(6m, Series(onlyTo, _food).Amounts.Sum());
        AssertSameSum(onlyFrom);
        AssertSameSum(onlyTo);
    }

    [Fact]
    public async Task The_account_filter_applies()
    {
        Book(_food, 1m, Day(2027, 1, 2), _giro);
        Book(_games, 2m, Day(2027, 1, 2), _spar);

        var giro = await _svc.GetCategorySpendingAsync(_alice.Id, 1, _giro.Id);
        var all = await _svc.GetCategorySpendingAsync(_alice.Id, 1);

        Assert.Equal(_food.Id, Assert.Single(giro.Trend.Series).Id);
        AssertSameSum(giro);
        Assert.Equal(2, all.Trend.Series.Count);
    }

    [Fact]
    public async Task Another_users_bookings_are_absent()
    {
        var bob = _db.AddUser("bob");
        var bobGiro = _db.Add(new Account { UserId = bob.Id, Name = "Bob Giro" });
        var bobCategory = _db.Add(new Category { UserId = bob.Id, Name = "Bob only" });
        _db.Add(new Transaction { UserId = bob.Id, AccountId = bobGiro.Id, CategoryId = bobCategory.Id, Type = TransactionType.Expense, Amount = 500m, Date = Day(2027, 1, 2) });
        Book(_food, 1m, Day(2027, 1, 2));

        var all = await _svc.GetCategorySpendingAsync(_alice.Id, 1);
        var bobsAccount = await _svc.GetCategorySpendingAsync(_alice.Id, 1, bobGiro.Id);

        Assert.Equal(_food.Id, Assert.Single(all.Trend.Series).Id);
        Assert.Empty(bobsAccount.Trend.Series);
    }

    [Fact]
    public async Task Without_expenses_there_are_labels_but_no_series()
    {
        Book(_food, 100m, Day(2027, 1, 2), type: TransactionType.Income);
        Book(null, 7m, Day(2027, 1, 2));   // no category

        var result = await _svc.GetCategorySpendingAsync(_alice.Id, 3);

        Assert.Equal(MonthLabels((2026, 11), (2026, 12), (2027, 1)), result.Trend.Labels);
        Assert.Empty(result.Trend.Series);
        Assert.Empty(result.Categories);
    }

    [Fact]
    public async Task The_month_trend_sums_income_and_expenses_per_calendar_month()
    {
        Book(_food, 100m, Day(2026, 11, 1), type: TransactionType.Income);
        Book(null, 7m, Day(2026, 11, 30).AddHours(23));      // without category, still an expense
        Book(_steam, 5m, Day(2027, 1, 1));
        Book(_food, 9m, Day(2026, 10, 31));                  // before the period

        var trend = await _svc.GetMonthTrendAsync(_alice.Id, 3);

        Assert.Equal(MonthLabels((2026, 11), (2026, 12), (2027, 1)), trend.Select(t => t.Label));
        Assert.Equal([(100m, 7m), (0m, 0m), (0m, 5m)], trend.Select(t => (t.Income, t.Expenses)));
    }
}
