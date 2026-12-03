using System.Net;
using System.Net.Http.Json;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;
using OtpNet;

namespace Klarix.Api.Tests.Desktop;

// Sign-in and user management in the Windows program are the server's: password, refresh with rotation, TOTP, users
// created by the administrator with their own data, roles checked on the server, the activity log.
[Collection(DesktopCollection.Name)]
public sealed class DesktopSignInTests(DesktopSignInTests.App app) : IClassFixture<DesktopSignInTests.App>
{
    public sealed class App : DesktopApp;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string RefreshCookie(HttpResponseMessage response) =>
        ApiHelpers.CookieValue(response, "klarix_refresh")!.Split(';')[0];

    private static string Totp(string base32, int stepOffset = 0) =>
        new Totp(Base32Encoding.ToBytes(base32)).ComputeTotp(DateTime.UtcNow.AddSeconds(30 * stepOffset));

    [Fact]
    public async Task A_user_created_by_the_administrator_signs_in_refreshes_and_is_kept_out_of_the_admin_area()
    {
        var userId = await app.CreateUserAsync("mitbewohner");

        var (token, login) = await app.LoginAsync("mitbewohner", DesktopApp.UserPassword);
        Assert.False(string.IsNullOrEmpty(token));
        var refreshCookie = RefreshCookie(login);
        // Plain http on loopback: the refresh cookie must not be marked Secure, or WebView2 would drop it.
        Assert.DoesNotContain("secure", ApiHelpers.CookieValue(login, "klarix_refresh")!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", ApiHelpers.CookieValue(login, "klarix_refresh")!, StringComparison.OrdinalIgnoreCase);

        // Refresh rotates the cookie; the old one is then a reuse.
        using (var client = app.Client(extraCookie: refreshCookie))
        {
            var refreshed = await client.PostAsync("/api/auth/refresh", null, Ct);
            Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
            Assert.NotEqual(refreshCookie, RefreshCookie(refreshed));
            var reused = await client.PostAsync("/api/auth/refresh", null, Ct);
            // The old cookie no longer signs in (right after the rotation the server answers "conflict", its grace for two tabs).
            Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);
        }

        // A normal user has no access to the program settings, the users or the activity log.
        using (var user = app.Client(token))
        {
            await (await user.GetAsync("/api/desktop", Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.AdminRequired);
            await (await user.PutAsJsonAsync("/api/desktop/autostart", new { enabled = true }, Ct))
                .ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.AdminRequired);
            await (await user.PostAsJsonAsync("/api/desktop/open", new { target = "data" }, Ct))
                .ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.AdminRequired);
            await (await user.GetAsync("/api/users", Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.AdminRequired);
            await (await user.GetAsync("/api/activity-log", Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.AdminRequired);
        }
        Assert.Empty(app.Host.Opened);
        Assert.False(app.Host.GetAutostart().Enabled);

        // The administrator sees the account in the user management and the sign-ins in the activity log.
        var admin = await app.AdminTokenAsync();
        using (var client = app.Client(admin))
        {
            var users = await (await client.GetAsync("/api/users", Ct)).Content.ReadAsStringAsync(Ct);
            Assert.Contains("\"mitbewohner\"", users);
            var log = await (await client.GetAsync($"/api/activity-log?userId={userId}&pageSize=50", Ct)).Content.ReadAsStringAsync(Ct);
            Assert.Contains("LoginSuccess", log);
        }
    }

    [Fact]
    public async Task Two_factor_with_an_authenticator_app_works_as_on_the_server()
    {
        await app.CreateUserAsync("zweifaktor");
        var (token, _) = await app.LoginAsync("zweifaktor", DesktopApp.UserPassword);

        string key;
        using (var client = app.Client(token))
        {
            var setup = await (await client.PostAsync("/api/profile/2fa/setup", null, Ct)).JsonAsync();
            key = setup.GetProperty("manualEntryKey").GetString()!.Replace(" ", "");
            var confirm = await client.PostAsJsonAsync("/api/profile/2fa/confirm", new { code = Totp(key) }, Ct);
            Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        }

        using var anonymous = app.Client();
        var login = await (await anonymous.PostAsJsonAsync("/api/auth/login", new { username = "zweifaktor", password = DesktopApp.UserPassword }, Ct)).JsonAsync();
        Assert.True(login.GetProperty("twoFactorRequired").GetBoolean());
        Assert.Equal(["totp"], login.GetProperty("methods").EnumerateArray().Select(m => m.GetString()).ToArray());

        var verified = await anonymous.PostAsJsonAsync("/api/auth/login/verify-2fa",
            new { twoFactorToken = login.GetProperty("twoFactorToken").GetString(), code = Totp(key, 1) }, Ct);
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        Assert.False(string.IsNullOrEmpty((await verified.JsonAsync()).GetProperty("token").GetString()));
    }
}
