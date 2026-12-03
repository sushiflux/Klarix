using System.Net;
using System.Net.Http.Json;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Desktop;

// First setup in the Windows program: no setup code, the first account becomes administrator, a second setup is refused.
[Collection(DesktopCollection.Name)]
public sealed class DesktopSetupTests(DesktopSetupTests.App app) : IClassFixture<DesktopSetupTests.App>
{
    // A data folder that still holds a setup code file (e.g. copied over from a server installation).
    public sealed class App : DesktopApp
    {
        protected override void BeforeStart(string dataPath) =>
            File.WriteAllText(Path.Combine(dataPath, SetupCodeService.FileName), "ABCD-EFGH-IJKL-MNOP" + Environment.NewLine);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task First_setup_without_a_code_creates_the_administrator_and_a_second_one_is_refused()
    {
        // No setup code anywhere: a leftover file was removed at the start, none was written.
        Assert.False(File.Exists(Path.Combine(app.DataPath, SetupCodeService.FileName)));
        Assert.True(app.LogContains("Das erste Konto wird im Programmfenster angelegt"));

        using var client = app.Client();
        var status = await (await client.GetAsync("/api/auth/setup-required", Ct)).JsonAsync();
        Assert.True(status.GetProperty("required").GetBoolean());
        Assert.False(status.GetProperty("codeRequired").GetBoolean());
        Assert.False(status.TryGetProperty("codeFile", out _));

        // Without the window cookie the setup cannot even be attempted.
        using (var outsider = app.Client(windowCookie: false))
        {
            var refused = await outsider.PostAsJsonAsync("/api/auth/setup",
                new { username = "uebernahme", password = TestSecrets.Password(), displayName = "X" }, Ct);
            await refused.ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.DesktopAccessDenied);
        }

        var response = await client.PostAsJsonAsync("/api/auth/setup",
            new { username = DesktopApp.AdminUser, password = DesktopApp.AdminPassword, displayName = "Fenster Admin" }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.JsonAsync();
        Assert.Equal("Administrator", body.GetProperty("role").GetString());
        var token = body.GetProperty("token").GetString()!;
        Assert.NotNull(ApiHelpers.CookieValue(response, "klarix_refresh"));

        // A code sent anyway changes nothing, and the second setup is refused whatever it carries.
        var second = await client.PostAsJsonAsync("/api/auth/setup",
            new { username = "zweiter", password = TestSecrets.Password(), displayName = "Zweiter", setupCode = "ABCD-EFGH-IJKL-MNOP" }, Ct);
        await second.ShouldBeErrorAsync(HttpStatusCode.Conflict, ErrorCodes.SetupAlreadyDone);
        var third = await client.PostAsJsonAsync("/api/auth/setup",
            new { username = "dritter", password = TestSecrets.Password(), displayName = "Dritter" }, Ct);
        await third.ShouldBeErrorAsync(HttpStatusCode.Conflict, ErrorCodes.SetupAlreadyDone);

        var after = await (await client.GetAsync("/api/auth/setup-required", Ct)).JsonAsync();
        Assert.False(after.GetProperty("required").GetBoolean());
        Assert.False(File.Exists(Path.Combine(app.DataPath, SetupCodeService.FileName)));

        // The activity log says how the administrator came to be.
        using var admin = app.Client(token);
        var log = await (await admin.GetAsync("/api/activity-log?pageSize=50", Ct)).Content.ReadAsStringAsync(Ct);
        Assert.Contains("Erster Administrator im Windows-Programm angelegt", log);
    }
}
