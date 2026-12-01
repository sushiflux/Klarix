using System.Net;
using System.Text.Json.Nodes;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Integration;

// The update settings over HTTP: the check frequency replaces the on/off switch and the selectable channel, and an
// older cached settings page that still sends the old members must not break anything.
public sealed class UpdateInstallSettingsTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<JsonNode> GetSettingsAsync(string admin)
    {
        using var client = app.Client(bearer: admin);
        return JsonNode.Parse(await client.GetStringAsync("/api/app-settings", Ct))!;
    }

    [Fact]
    public async Task The_settings_carry_the_frequency_and_not_the_removed_members()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();

        var settings = (await GetSettingsAsync(admin)).AsObject();

        Assert.Equal("start", (string?)settings["updateCheckFrequency"]);
        Assert.False(settings.ContainsKey("updateCheckEnabled"));
        Assert.False(settings.ContainsKey("updateChannel"));
    }

    [Fact]
    public async Task The_frequency_can_be_saved_and_is_in_the_audit_trail_by_name()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();

        var response = await ApiHelpers.SaveSettingsAsync(app, admin, await app.StepUpAsync(admin), s => s["updateCheckFrequency"] = "weekly");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("weekly", (string?)(await GetSettingsAsync(admin))["updateCheckFrequency"]);
        Assert.Equal("Geändert: updateCheckFrequency",
            await app.ScalarAsync("SELECT \"Detail\" FROM \"ActivityLogs\" WHERE \"Action\" = 'SettingsSaved' ORDER BY \"Id\" DESC LIMIT 1"));
        await ApiHelpers.SaveSettingsAsync(app, admin, await app.StepUpAsync(admin), s => s["updateCheckFrequency"] = "start");
    }

    [Fact]
    public async Task An_older_page_that_still_sends_the_old_members_changes_nothing_and_gets_no_error()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        await ApiHelpers.SaveSettingsAsync(app, admin, await app.StepUpAsync(admin), s => s["updateCheckFrequency"] = "daily");

        var response = await ApiHelpers.SaveSettingsAsync(app, admin, await app.StepUpAsync(admin), s =>
        {
            s.Remove("updateCheckFrequency");
            s["updateCheckEnabled"] = false;
            s["updateChannel"] = "nightly";
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("daily", (string?)(await GetSettingsAsync(admin))["updateCheckFrequency"]);   // a missing frequency keeps the stored one
        Assert.Equal(0L, await app.ScalarAsync("SELECT COUNT(*) FROM \"SystemSettings\" WHERE \"Key\" IN ('update.channel', 'update.checkEnabled')"));
        await ApiHelpers.SaveSettingsAsync(app, admin, await app.StepUpAsync(admin), s => s["updateCheckFrequency"] = "start");
    }

    [Theory]
    [InlineData("hourly")]
    [InlineData("")]
    [InlineData("MANUAL")]
    [InlineData("start ")]
    public async Task A_frequency_that_is_not_one_of_the_four_is_a_validation_error(string value)
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();

        var response = await ApiHelpers.SaveSettingsAsync(app, admin, await app.StepUpAsync(admin), s => s["updateCheckFrequency"] = value);

        var body = await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed");
        Assert.Contains("start, daily, weekly", body.GetProperty("fields").GetProperty("updateCheckFrequency").GetString());
    }

    [Fact]
    public async Task A_stored_old_switch_that_was_off_reads_as_manual()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        await app.ExecuteSqlAsync("DELETE FROM \"SystemSettings\" WHERE \"Key\" = 'update.checkFrequency'");
        await app.ExecuteSqlAsync("INSERT INTO \"SystemSettings\" (\"Key\", \"Value\") VALUES ('update.checkEnabled', 'false') ON CONFLICT (\"Key\") DO UPDATE SET \"Value\" = 'false'");

        Assert.Equal("manual", (string?)(await GetSettingsAsync(admin))["updateCheckFrequency"]);
        using var client = app.Client(bearer: admin);
        Assert.Equal("manual", (string?)JsonNode.Parse(await client.GetStringAsync("/api/updates", Ct))!["checkFrequency"]);

        await app.ExecuteSqlAsync("DELETE FROM \"SystemSettings\" WHERE \"Key\" = 'update.checkEnabled'");
    }

    [Fact]
    public async Task A_normal_user_does_not_see_the_update_settings_at_all()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        await ApiHelpers.CreateUserAsync(app, admin, "pt-bert");
        var user = (await ApiHelpers.LoginAsync(app, "pt-bert")).Token;
        using var client = app.Client(bearer: user);

        var settings = JsonNode.Parse(await client.GetStringAsync("/api/app-settings", Ct))!.AsObject();

        Assert.False(settings.ContainsKey("updateCheckFrequency"));
    }
}
