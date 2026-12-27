using System.Net;
using System.Text.Json;
using Klarix.Api.Data.Models;
using Klarix.Api.Tests.Parity;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Integration;

// The dashboard through the real API: the shape of categoryTrend and the stored chart settings. All data is invented.
public sealed class DashboardApiTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_category_trend_has_labels_and_one_series_per_booked_category()
    {
        var person = await ParityPerson.CreateAsync(app, "dash-trend");
        int foodId, fruitId;
        await using (var db = await person.Factory.CreateDbContextAsync(Ct))
        {
            var food = new Category { UserId = person.UserId, Name = "Food", Color = "#111111" };
            db.Categories.Add(food);
            await db.SaveChangesAsync(Ct);
            var fruit = new Category { UserId = person.UserId, Name = "Fruit", Color = "#222222", ParentCategoryId = food.Id };
            db.Categories.Add(fruit);
            await db.SaveChangesAsync(Ct);
            foreach (var (category, amount) in new[] { (food, 2.50m), (fruit, 10.01m) })
                db.Transactions.Add(new Transaction { UserId = person.UserId, CategoryId = category.Id, Amount = amount, Description = "Testbuchung", Type = TransactionType.Expense, Date = DateTime.Today });
            await db.SaveChangesAsync(Ct);
            (foodId, fruitId) = (food.Id, fruit.Id);
        }

        var dashboard = await person.GetJsonAsync("/api/dashboard?catMonths=3");

        var trend = dashboard.GetProperty("categoryTrend");
        Assert.Equal(3, trend.GetProperty("labels").GetArrayLength());
        var series = trend.GetProperty("series").EnumerateArray().ToList();
        Assert.Equal([fruitId, foodId], series.Select(s => s.GetProperty("id").GetInt32()));
        Assert.Equal("Fruit", series[0].GetProperty("name").GetString());
        Assert.Equal("#222222", series[0].GetProperty("color").GetString());
        Assert.Equal(foodId, series[0].GetProperty("parentId").GetInt32());
        Assert.Equal("Food", series[0].GetProperty("parentName").GetString());
        // Present and null, although the API otherwise leaves null fields out.
        Assert.Equal(JsonValueKind.Null, series[1].GetProperty("parentId").ValueKind);
        Assert.Equal(JsonValueKind.Null, series[1].GetProperty("parentName").ValueKind);
        Assert.Equal([0m, 0m, 10.01m], series[0].GetProperty("amounts").EnumerateArray().Select(a => a.GetDecimal()));
        Assert.Equal(12.51m, dashboard.GetProperty("categorySpending").EnumerateArray().Sum(c => c.GetProperty("amount").GetDecimal()));
    }

    // Every current variant, the older values stored by earlier versions, and values no version knows.
    [Theory]
    [InlineData("""{"months":6,"trendVariant":"bar","catVariant":"bar"}""")]
    [InlineData("""{"trendVariant":"area","catVariant":"column"}""")]
    [InlineData("""{"trendVariant":"donut","catVariant":"line"}""")]
    [InlineData("""{"trendVariant":"net","catVariant":"area"}""")]
    [InlineData("""{"trendVariant":"saved","catVariant":"donut"}""")]
    [InlineData("""{"trendVariant":"polarArea","catVariant":"polar"}""")]
    [InlineData("""{"trendVariant":"something-new","catVariant":17,"other":[1,2]}""")]
    public async Task Chart_settings_are_returned_as_stored_and_do_not_break_the_dashboard(string settings)
    {
        var person = await ParityPerson.CreateAsync(app, "dash-set");

        var saved = await person.SendRawJsonAsync(HttpMethod.Put, "/api/dashboard/settings", settings);

        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        var read = await person.GetJsonAsync("/api/dashboard/settings");
        Assert.Equal(settings, read.GetRawText());
        await person.GetJsonAsync("/api/dashboard");
    }

    // One bucket per month and series is built and sent: without a limit a single request asks for tens of thousands of them.
    [Theory]
    [InlineData("months=0")]
    [InlineData("months=-2147483648")]
    [InlineData("months=121")]
    [InlineData("catMonths=0")]
    [InlineData("catMonths=121")]
    [InlineData("catMonths=24000")]
    [InlineData("catMonths=2147483647")]
    public async Task A_number_of_months_outside_1_to_120_is_refused(string query)
    {
        var person = await ParityPerson.CreateAsync(app, "dash-months");
        using var client = person.Client();

        var response = await client.GetAsync("/api/dashboard?" + query, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", (await response.JsonAsync()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_longest_period_and_a_range_up_to_the_last_possible_day_are_answered()
    {
        var person = await ParityPerson.CreateAsync(app, "dash-limits");

        var longest = await person.GetJsonAsync("/api/dashboard?months=120&catMonths=120");
        Assert.Equal(120, longest.GetProperty("categoryTrend").GetProperty("labels").GetArrayLength());

        foreach (var query in new[] { "from=0001-01-01&to=9999-12-31", "from=9999-12-01&to=9999-12-31", "to=9999-12-31" })
        {
            var labels = (await person.GetJsonAsync("/api/dashboard?" + query)).GetProperty("categoryTrend").GetProperty("labels");
            Assert.EndsWith("31.12", labels[labels.GetArrayLength() - 1].GetString());
        }
    }
}
