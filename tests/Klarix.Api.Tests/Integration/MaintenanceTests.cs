using System.Net;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Integration;

// Maintenance mode is a database setting read on every API request: administrators keep working,
// everybody else gets 503 with the operator's message, and sign-in, the public notice and the health check stay open.
public class MaintenanceTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Maintenance_closes_the_API_for_regular_users_but_not_for_administrators_and_can_be_switched_off_again()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        await ApiHelpers.CreateUserAsync(app, admin, "maintainee");
        var user = (await ApiHelpers.LoginAsync(app, "maintainee")).Token;

        var on = await ApiHelpers.SaveSettingsAsync(app, admin, await app.StepUpAsync(admin),
            s => { s["maintenanceEnabled"] = true; s["maintenanceMessage"] = "Wartung bis 18 Uhr."; });
        Assert.Equal(HttpStatusCode.OK, on.StatusCode);

        try
        {
            using var regular = app.Client(bearer: user);
            var blocked = await regular.GetAsync("/api/accounts", Ct);
            var body = await blocked.ShouldBeErrorAsync(HttpStatusCode.ServiceUnavailable, "maintenance");
            Assert.Equal("Wartung bis 18 Uhr.", body.GetProperty("message").GetString());
            Assert.True(blocked.Headers.RetryAfter is not null);

            using var anonymous = app.Client();
            Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/api/health", Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/api/app-settings/public", Ct)).StatusCode);
            Assert.Contains("Wartung bis 18 Uhr.", await anonymous.GetStringAsync("/api/app-settings/public", Ct));

            using var administrator = app.Client(bearer: admin);
            Assert.Equal(HttpStatusCode.OK, (await administrator.GetAsync("/api/accounts", Ct)).StatusCode);

            // Signing in stays possible, otherwise the administrator could not get back in to switch it off.
            Assert.Equal(HttpStatusCode.OK, (await ApiHelpers.LoginAsync(app, "maintainee")).Response.StatusCode);
        }
        finally
        {
            var off = await ApiHelpers.SaveSettingsAsync(app, admin, await app.StepUpAsync(admin), s => s["maintenanceEnabled"] = false);
            Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        }

        using var again = app.Client(bearer: user);
        Assert.Equal(HttpStatusCode.OK, (await again.GetAsync("/api/accounts", Ct)).StatusCode);
    }
}
