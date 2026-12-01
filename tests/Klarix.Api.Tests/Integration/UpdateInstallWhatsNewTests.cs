using System.Net;
using System.Text.Json;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Integration;

// "Alle Änderungen anzeigen": GET /api/whats-new/history?limit=0 returns every entry of the channel; other limits are 1 to 100.
public sealed class UpdateInstallWhatsNewTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<HttpResponseMessage> HistoryAsync(string admin, string query)
    {
        using var client = app.Client(bearer: admin);
        return await client.GetAsync("/api/whats-new/history" + query, Ct);
    }

    private static int Count(JsonElement body) => body.GetProperty("entries").GetArrayLength();

    [Fact]
    public async Task Limit_zero_returns_all_entries_of_the_channel_and_a_limit_returns_at_most_that_many()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();

        var all = await (await HistoryAsync(admin, "?limit=0")).JsonAsync();
        var one = await (await HistoryAsync(admin, "?limit=1")).JsonAsync();
        var hundred = await (await HistoryAsync(admin, "?limit=100")).JsonAsync();
        var byDefault = await (await HistoryAsync(admin, "")).JsonAsync();

        Assert.True(Count(all) >= Count(hundred));
        Assert.True(Count(one) <= 1);
        Assert.True(Count(byDefault) <= 20);
        Assert.False(all.GetProperty("autoOpen").GetBoolean());
    }

    [Theory]
    [InlineData("?limit=-1")]
    [InlineData("?limit=101")]
    [InlineData("?limit=1000000")]
    public async Task Any_other_limit_is_a_validation_error_on_the_limit_field(string query)
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();

        var body = await (await HistoryAsync(admin, query)).ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed");

        Assert.True(body.GetProperty("fields").TryGetProperty("limit", out _));
    }

    [Fact]
    public async Task A_normal_user_reads_the_history_without_the_admin_lines_and_the_unseen_entry_is_at_most_one()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        await ApiHelpers.CreateUserAsync(app, admin, "pt-carla");
        var user = (await ApiHelpers.LoginAsync(app, "pt-carla")).Token;
        using var client = app.Client(bearer: user);

        var history = await (await client.GetAsync("/api/whats-new/history?limit=0", Ct)).JsonAsync();
        var unseen = await (await client.GetAsync("/api/whats-new", Ct)).JsonAsync();

        Assert.DoesNotContain("adminAreas", history.GetRawText());
        Assert.True(Count(unseen) <= 1);
    }
}
