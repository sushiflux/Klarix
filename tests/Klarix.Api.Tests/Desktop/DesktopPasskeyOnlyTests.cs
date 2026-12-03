using System.Net;
using System.Net.Http.Json;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Klarix.Api.Tests.Integration;
using OtpNet;

namespace Klarix.Api.Tests.Desktop;

// Two-factor must never get weaker in the program: passkeys are hidden there, so an account whose only second factor is a
// passkey would sign in with the password alone. It is refused instead, with a message that says how to continue.
[Collection(DesktopCollection.Name)]
public sealed class DesktopPasskeyOnlyTests(DesktopPasskeyOnlyTests.App app) : IClassFixture<DesktopPasskeyOnlyTests.App>
{
    public sealed class App : DesktopApp;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // A stored passkey for the account (the program cannot enrol one, it can only meet one that was taken over).
    private async Task AddPasskeyAsync(int userId)
    {
        await using var db = await app.App.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync(Ct);
        db.WebAuthnCredentials.Add(new WebAuthnCredential
        {
            UserId = userId, CredentialId = [1, 2, 3, (byte)userId], PublicKey = [9], Name = "Schlüssel", IsDiscoverable = false,
            AaGuid = Guid.Empty, CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync(Ct);
    }

    private static async Task<JsonElementResult> Login(HttpClient client, string username, string language)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = JsonContent.Create(new { username, password = DesktopApp.UserPassword }) };
        request.Headers.Add("Accept-Language", language);
        var response = await client.SendAsync(request, Ct);
        return new JsonElementResult(response, await response.JsonAsync());
    }

    private sealed record JsonElementResult(HttpResponseMessage Response, System.Text.Json.JsonElement Body);

    [Fact]
    public async Task An_account_whose_only_second_factor_is_a_passkey_cannot_sign_in_with_the_password_alone()
    {
        var userId = await app.CreateUserAsync("nur-passkey");
        await AddPasskeyAsync(userId);

        using var client = app.Client();
        var german = await Login(client, "nur-passkey", "de");
        var english = await Login(client, "nur-passkey", "en");

        Assert.Equal(HttpStatusCode.Forbidden, german.Response.StatusCode);
        Assert.Equal(ErrorCodes.PasskeyOnlyUnavailable, german.Body.GetProperty("code").GetString());
        Assert.Equal("auth.passkey_only_unavailable", english.Body.GetProperty("code").GetString());
        Assert.False(german.Body.TryGetProperty("token", out _));
        Assert.False(german.Body.TryGetProperty("twoFactorRequired", out _));
        Assert.Matches("^[0-9A-F]{10}$", german.Body.GetProperty("errorId").GetString()!);

        // The message names the cause and both ways out, in both languages.
        var de = german.Body.GetProperty("message").GetString()!;
        var en = english.Body.GetProperty("message").GetString()!;
        Assert.Contains("nur mit einem Passkey", de);
        Assert.Contains("Authenticator-App", de);
        Assert.Contains("Administrator", de);
        Assert.Contains("only by a passkey", en);
        Assert.Contains("authenticator app", en);
        Assert.Contains("administrator", en);

        // The refusal is in the activity log, and no session was created.
        using var admin = app.Client(await app.AdminTokenAsync());
        var log = await (await admin.GetAsync($"/api/activity-log?userId={userId}&pageSize=50", Ct)).Content.ReadAsStringAsync(Ct);
        Assert.Contains("LoginFailed", log);
        Assert.DoesNotContain("LoginSuccess", log);
    }

    [Fact]
    public async Task A_wrong_password_still_gives_the_normal_error_and_does_not_tell_that_a_passkey_exists()
    {
        var userId = await app.CreateUserAsync("nur-passkey-falsch");
        await AddPasskeyAsync(userId);

        using var client = app.Client();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username = "nur-passkey-falsch", password = TestSecrets.Password() }, Ct);

        await response.ShouldBeErrorAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
    }

    [Fact]
    public async Task An_account_with_an_authenticator_app_as_well_signs_in_with_that_app_only()
    {
        var userId = await app.CreateUserAsync("passkey-und-app");
        var (token, _) = await app.LoginAsync("passkey-und-app", DesktopApp.UserPassword);
        string key;
        using (var client = app.Client(token))
        {
            var setup = await (await client.PostAsync("/api/profile/2fa/setup", null, Ct)).JsonAsync();
            key = setup.GetProperty("manualEntryKey").GetString()!.Replace(" ", "");
            var code = new Totp(Base32Encoding.ToBytes(key)).ComputeTotp(DateTime.UtcNow);
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/profile/2fa/confirm", new { code }, Ct)).StatusCode);
        }
        await AddPasskeyAsync(userId);

        using var anonymous = app.Client();
        var login = await Login(anonymous, "passkey-und-app", "de");

        Assert.Equal(HttpStatusCode.OK, login.Response.StatusCode);
        Assert.True(login.Body.GetProperty("twoFactorRequired").GetBoolean());
        Assert.Equal(["totp"], login.Body.GetProperty("methods").EnumerateArray().Select(m => m.GetString()).ToArray());
    }

    [Fact]
    public async Task An_account_without_any_second_factor_signs_in_as_before()
    {
        await app.CreateUserAsync("ohne-zweiten-faktor");

        var (token, _) = await app.LoginAsync("ohne-zweiten-faktor", DesktopApp.UserPassword);

        Assert.False(string.IsNullOrEmpty(token));
    }
}

// Turning the authenticator app off must not leave an account that only has a passkey: the program refuses its sign-in then, and
// a sole administrator could not get back in. Its own app, so the sign-ins of these tests do not count against the other class.
[Collection(DesktopCollection.Name)]
public sealed class DesktopTotpDisableWithPasskeyTests(DesktopTotpDisableWithPasskeyTests.App app) : IClassFixture<DesktopTotpDisableWithPasskeyTests.App>
{
    public sealed class App : DesktopApp;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task AddPasskeyAsync(int userId)
    {
        await using var db = await app.App.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync(Ct);
        db.WebAuthnCredentials.Add(new WebAuthnCredential
        {
            UserId = userId, CredentialId = [1, 2, 3, (byte)userId], PublicKey = [9], Name = "Schlüssel", IsDiscoverable = false,
            AaGuid = Guid.Empty, CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync(Ct);
    }

    private static async Task<(HttpResponseMessage Response, System.Text.Json.JsonElement Body)> LoginAsync(HttpClient client, string username)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username, password = DesktopApp.UserPassword }, Ct);
        return (response, await response.JsonAsync());
    }

    // Turns the authenticator app on for a signed-in account (the whole setup and confirmation, as the profile page does).
    private static async Task EnableTotpAsync(HttpClient client)
    {
        var setup = await (await client.PostAsync("/api/profile/2fa/setup", null, Ct)).JsonAsync();
        var key = setup.GetProperty("manualEntryKey").GetString()!.Replace(" ", "");
        var code = new Totp(Base32Encoding.ToBytes(key)).ComputeTotp(DateTime.UtcNow);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/profile/2fa/confirm", new { code }, Ct)).StatusCode);
    }

    private static async Task<HttpResponseMessage> DisableTotpAsync(HttpClient client, string language)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/profile/2fa/disable")
        {
            Content = JsonContent.Create(new { password = DesktopApp.UserPassword }),
        };
        request.Headers.Add("Accept-Language", language);
        return await client.SendAsync(request, Ct);
    }

    [Fact]
    public async Task Turning_the_authenticator_app_off_is_refused_while_a_passkey_is_stored_so_the_account_cannot_lock_itself_out()
    {
        var userId = await app.CreateUserAsync("app-und-passkey");
        var (token, _) = await app.LoginAsync("app-und-passkey", DesktopApp.UserPassword);
        using var client = app.Client(token);
        await EnableTotpAsync(client);
        await AddPasskeyAsync(userId);

        var german = await DisableTotpAsync(client, "de");
        var english = await DisableTotpAsync(client, "en");

        var de = await german.ShouldBeErrorAsync(HttpStatusCode.Conflict, ErrorCodes.TwoFactorBlockedByPasskey);
        var en = await english.ShouldBeErrorAsync(HttpStatusCode.Conflict, ErrorCodes.TwoFactorBlockedByPasskey);
        Assert.Contains("Passkey", de.GetProperty("message").GetString());
        Assert.Contains("passkey", en.GetProperty("message").GetString());

        // Nothing changed: the account still asks for the authenticator app and can still sign in with it.
        using var anonymous = app.Client();
        var login = await LoginAsync(anonymous, "app-und-passkey");
        Assert.Equal(HttpStatusCode.OK, login.Response.StatusCode);
        Assert.True(login.Body.GetProperty("twoFactorRequired").GetBoolean());
    }

    [Fact]
    public async Task Turning_the_authenticator_app_off_works_once_the_passkey_is_gone_and_without_a_passkey()
    {
        var userId = await app.CreateUserAsync("app-ohne-passkey");
        var (token, _) = await app.LoginAsync("app-ohne-passkey", DesktopApp.UserPassword);
        using var client = app.Client(token);
        await EnableTotpAsync(client);
        await AddPasskeyAsync(userId);
        Assert.Equal(HttpStatusCode.Conflict, (await DisableTotpAsync(client, "de")).StatusCode);

        await using (var db = await app.App.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync(Ct))
            await db.WebAuthnCredentials.Where(c => c.UserId == userId).ExecuteDeleteAsync(Ct);

        Assert.Equal(HttpStatusCode.NoContent, (await DisableTotpAsync(client, "de")).StatusCode);
        using var anonymous = app.Client();
        Assert.False((await LoginAsync(anonymous, "app-ohne-passkey")).Body.TryGetProperty("twoFactorRequired", out _));
    }
}

// On the server the same account signs in as ever: the passkey is offered as its second factor.
public sealed class ServerPasskeyOnlyTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task On_the_server_a_passkey_is_still_offered_as_the_second_factor()
    {
        var admin = await app.AdminTokenAsync();
        var userId = await ApiHelpers.CreateUserAsync(app, admin, "nur-passkey-server");
        await app.ExecuteSqlAsync($"INSERT INTO \"WebAuthnCredentials\" (\"UserId\",\"CredentialId\",\"PublicKey\",\"SignCount\",\"Name\",\"IsDiscoverable\",\"AaGuid\",\"CreatedAt\") " +
                                  $"VALUES ({userId}, X'{userId:x8}01', X'01', 0, 'Laptop', 0, '00000000-0000-0000-0000-000000000000', {EfSqlFormat.Now()})");

        using var client = app.Client();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username = "nur-passkey-server", password = ApiHelpers.UserPassword }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.JsonAsync();
        Assert.True(body.GetProperty("twoFactorRequired").GetBoolean());
        Assert.Equal(["webauthn"], body.GetProperty("methods").EnumerateArray().Select(m => m.GetString()).ToArray());
    }

    [Fact]
    public async Task On_the_server_the_authenticator_app_can_be_turned_off_while_a_passkey_is_stored()
    {
        var admin = await app.AdminTokenAsync();
        var userId = await ApiHelpers.CreateUserAsync(app, admin, "app-und-passkey-server");
        var signedIn = await ApiHelpers.LoginAsync(app, "app-und-passkey-server");
        using var client = app.Client(bearer: signedIn.Token);
        var setup = await (await client.PostAsync("/api/profile/2fa/setup", null, Ct)).JsonAsync();
        var key = setup.GetProperty("manualEntryKey").GetString()!.Replace(" ", "");
        var code = new Totp(Base32Encoding.ToBytes(key)).ComputeTotp(DateTime.UtcNow);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/profile/2fa/confirm", new { code }, Ct)).StatusCode);
        await app.ExecuteSqlAsync($"INSERT INTO \"WebAuthnCredentials\" (\"UserId\",\"CredentialId\",\"PublicKey\",\"SignCount\",\"Name\",\"IsDiscoverable\",\"AaGuid\",\"CreatedAt\") " +
                                  $"VALUES ({userId}, X'{userId:x8}02', X'01', 0, 'Laptop', 0, '00000000-0000-0000-0000-000000000000', {EfSqlFormat.Now()})");

        var response = await client.PostAsJsonAsync("/api/profile/2fa/disable", new { password = ApiHelpers.UserPassword }, Ct);

        // The passkey stays the second factor there, so nothing is locked out.
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
}
