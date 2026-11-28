using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Klarix.Api.Tests.Support;
using OtpNet;

namespace Klarix.Api.Tests.Integration;

// Wave 7 security fixes through the real app (contract: backend-api.md section 20). Every test is the
// regression test of one finding of review wave 6 / pentest wave 6.
public class SecurityWave7Tests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int _names;
    private static string NewName(string prefix) => $"{prefix}w7{Interlocked.Increment(ref _names)}";

    private async Task<ApiHelpers.SignedIn> NewUserAsync(string prefix)
    {
        var admin = await app.AdminTokenAsync();
        var name = NewName(prefix);
        await ApiHelpers.CreateUserAsync(app, admin, name);
        return await ApiHelpers.LoginAsync(app, name);
    }

    private static string Totp(string base32, int stepOffset = 0) =>
        new Totp(Base32Encoding.ToBytes(base32)).ComputeTotp(DateTime.UtcNow.AddSeconds(30 * stepOffset));

    private static string CookieHeader(HttpResponseMessage response) =>
        ApiHelpers.CookieValue(response, "klarix_refresh")!.Split(';')[0];

    private async Task<string> StepUpAsync(string bearer, string? code = null)
    {
        using var client = app.Client(bearer: bearer);
        var response = await client.PostAsJsonAsync("/api/auth/step-up", new { password = ApiHelpers.UserPassword, code }, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.JsonAsync()).GetProperty("stepUpToken").GetString()!;
    }

    private static HttpRequestMessage Request(HttpMethod method, string url, object? body = null, string? stepUp = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (stepUp is not null) request.Headers.Add("X-Klarix-StepUp", stepUp);
        return request;
    }

    // ---------- review HIGH 1: 2FA re-setup ----------

    [Fact]
    public async Task While_TOTP_is_active_a_new_setup_needs_step_up_and_the_active_TOTP_stays()
    {
        PgTest.Require();
        var user = await NewUserAsync("totp");
        using var client = app.Client(bearer: user.Token);

        var first = await (await client.PostAsync("/api/profile/2fa/setup", null, Ct)).JsonAsync();
        var key = first.GetProperty("manualEntryKey").GetString()!;
        Assert.True((await client.PostAsJsonAsync("/api/profile/2fa/confirm", new { code = Totp(key) }, Ct)).IsSuccessStatusCode);

        // A stolen access token alone can no longer start replacing (and so switching off) the factor.
        await (await client.PostAsync("/api/profile/2fa/setup", null, Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.step_up_required");
        var status = await (await client.GetAsync("/api/profile/2fa/status", Ct)).JsonAsync();
        Assert.True(status.GetProperty("enabled").GetBoolean());
        Assert.False(status.GetProperty("setupPending").GetBoolean());

        // Step-up needs password AND the current TOTP; then the setup is only pending.
        var stepUp = await StepUpAsync(user.Token, Totp(key, stepOffset: 1));
        var second = await client.SendAsync(Request(HttpMethod.Post, "/api/profile/2fa/setup", stepUp: stepUp), Ct);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var newKey = (await second.JsonAsync()).GetProperty("manualEntryKey").GetString()!;
        status = await (await client.GetAsync("/api/profile/2fa/status", Ct)).JsonAsync();
        Assert.True(status.GetProperty("enabled").GetBoolean());
        Assert.True(status.GetProperty("setupPending").GetBoolean());

        var confirm = await client.PostAsJsonAsync("/api/profile/2fa/confirm", new { code = Totp(newKey) }, Ct);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        Assert.Equal(10, (await confirm.JsonAsync()).GetProperty("recoveryCodes").GetArrayLength());
        status = await (await client.GetAsync("/api/profile/2fa/status", Ct)).JsonAsync();
        Assert.False(status.GetProperty("setupPending").GetBoolean());

        await (await client.PostAsJsonAsync("/api/profile/2fa/confirm", new { code = Totp(newKey, 1) }, Ct))
            .ShouldBeErrorAsync(HttpStatusCode.BadRequest, "two_factor.no_setup_pending");
    }

    // ---------- review HIGH 2: passkeys ----------

    [Fact]
    public async Task Registering_and_deleting_passkeys_needs_step_up()
    {
        PgTest.Require();
        var user = await NewUserAsync("pk");
        using var client = app.Client(bearer: user.Token);

        await (await client.PostAsJsonAsync("/api/profile/webauthn/register/begin", new { discoverable = true }, Ct))
            .ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.step_up_required");
        await (await client.PostAsJsonAsync("/api/profile/webauthn/register/complete",
                new { ceremonyKey = "x", attestationResponse = new { }, name = "n", discoverable = true }, Ct))
            .ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.step_up_required");
        await (await client.DeleteAsync("/api/profile/webauthn/1", Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.step_up_required");

        var stepUp = await StepUpAsync(user.Token);
        var begin = await client.SendAsync(Request(HttpMethod.Post, "/api/profile/webauthn/register/begin", new { discoverable = true }, stepUp), Ct);
        Assert.Equal(HttpStatusCode.OK, begin.StatusCode);
        Assert.True((await begin.JsonAsync()).TryGetProperty("ceremonyKey", out _));

        // Unknown (or foreign) id: 404, not a silent 204.
        await (await client.SendAsync(Request(HttpMethod.Delete, "/api/profile/webauthn/999999", stepUp: stepUp), Ct))
            .ShouldBeErrorAsync(HttpStatusCode.NotFound, "not_found");

        await app.ExecuteSqlAsync($"INSERT INTO \"WebAuthnCredentials\" (\"UserId\",\"CredentialId\",\"PublicKey\",\"SignCount\",\"Name\",\"IsDiscoverable\",\"AaGuid\",\"CreatedAt\") " +
                                  $"VALUES ({user.UserId}, '\\x{user.UserId:x8}01'::bytea, '\\x01'::bytea, 0, 'Laptop', true, '00000000-0000-0000-0000-000000000000', now())");
        var id = Convert.ToInt32(await app.ScalarAsync($"SELECT \"Id\" FROM \"WebAuthnCredentials\" WHERE \"UserId\" = {user.UserId}"));
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(Request(HttpMethod.Delete, $"/api/profile/webauthn/{id}", stepUp: stepUp), Ct)).StatusCode);
        Assert.Equal(1L, await app.ScalarAsync($"SELECT COUNT(*) FROM \"ActivityLogs\" WHERE \"UserId\" = {user.UserId} AND \"Action\" = 'PasskeyRemoved' AND \"Detail\" LIKE '%Laptop%'"));
    }

    [Fact]
    public async Task An_admin_password_reset_removes_the_passkeys_of_the_account()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var user = await NewUserAsync("reset");
        await app.ExecuteSqlAsync($"INSERT INTO \"WebAuthnCredentials\" (\"UserId\",\"CredentialId\",\"PublicKey\",\"SignCount\",\"Name\",\"IsDiscoverable\",\"AaGuid\",\"CreatedAt\") " +
                                  $"VALUES ({user.UserId}, '\\x{user.UserId:x8}02'::bytea, '\\x01'::bytea, 0, 'Angreifer', true, '00000000-0000-0000-0000-000000000000', now())");

        using var adminClient = app.Client(bearer: admin);
        var reset = await adminClient.SendAsync(Request(HttpMethod.Put, $"/api/users/{user.UserId}/password",
            new { newPassword = TestSecrets.Password() }, await app.StepUpAsync(admin)), Ct);
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        Assert.Equal(0L, await app.ScalarAsync($"SELECT COUNT(*) FROM \"WebAuthnCredentials\" WHERE \"UserId\" = {user.UserId}"));
        Assert.Equal(1L, await app.ScalarAsync($"SELECT COUNT(*) FROM \"ActivityLogs\" WHERE \"TargetUserId\" = {user.UserId} AND \"Action\" = 'PasskeyRemoved'"));
        using var old = app.Client(bearer: user.Token);
        await (await old.GetAsync("/api/profile", Ct)).ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.session_revoked");
    }

    // ---------- review MEDIUM 4: logout without a valid access token ----------

    [Fact]
    public async Task Logout_without_an_access_token_revokes_the_refresh_cookie()
    {
        PgTest.Require();
        var user = await NewUserAsync("logout");
        var cookie = CookieHeader(user.Response);

        using var anonymous = app.Client();            // no Authorization header at all (expired token case)
        var logout = Request(HttpMethod.Post, "/api/auth/logout");
        logout.Headers.Add("Cookie", cookie);
        var response = await anonymous.SendAsync(logout, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("klarix_refresh=;", ApiHelpers.CookieValue(response, "klarix_refresh") ?? "");

        var refresh = Request(HttpMethod.Post, "/api/auth/refresh");
        refresh.Headers.Add("Cookie", cookie);
        await (await anonymous.SendAsync(refresh, Ct)).ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.refresh_invalid");

        // Idempotent: again, without a cookie, with an unknown cookie, with an expired bearer.
        var again = Request(HttpMethod.Post, "/api/auth/logout");
        again.Headers.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.SendAsync(again, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.PostAsync("/api/auth/logout", null, Ct)).StatusCode);
        using var garbage = app.Client(bearer: TestSecrets.ForgedAdminJwt("klarix-api", "klarix-ui"));
        var unknown = Request(HttpMethod.Post, "/api/auth/logout");
        unknown.Headers.Add("Cookie", "klarix_refresh=unknown");
        Assert.Equal(HttpStatusCode.OK, (await garbage.SendAsync(unknown, Ct)).StatusCode);
    }

    [Fact]
    public async Task Logout_still_needs_the_CSRF_header()
    {
        PgTest.Require();
        using var client = app.Client(csrf: false);
        await (await client.PostAsync("/api/auth/logout", null, Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "csrf_header_missing");
    }

    // ---------- review LOW 8: refresh reuse ends the access tokens ----------

    [Fact]
    public async Task Refresh_token_reuse_ends_the_access_tokens_too()
    {
        PgTest.Require();
        var user = await NewUserAsync("reuse");
        var first = CookieHeader(user.Response);
        using var client = app.Client();
        var rotate = Request(HttpMethod.Post, "/api/auth/refresh");
        rotate.Headers.Add("Cookie", first);
        var rotated = await client.SendAsync(rotate, Ct);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var token = (await rotated.JsonAsync()).GetProperty("token").GetString()!;

        await app.ExecuteSqlAsync($"UPDATE \"RefreshTokens\" SET \"RevokedAt\" = now() - interval '10 minutes' WHERE \"UserId\" = {user.UserId} AND \"ReplacedByTokenHash\" IS NOT NULL");
        var reuse = Request(HttpMethod.Post, "/api/auth/refresh");
        reuse.Headers.Add("Cookie", first);
        await (await client.SendAsync(reuse, Ct)).ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.refresh_reused");

        using var withToken = app.Client(bearer: token);
        await (await withToken.GetAsync("/api/profile", Ct)).ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.session_revoked");
    }

    [Fact]
    public async Task Existing_refresh_tokens_of_the_current_session_version_keep_working()
    {
        PgTest.Require();
        var user = await NewUserAsync("sv");
        Assert.Equal(1L, await app.ScalarAsync($"SELECT COUNT(*) FROM \"RefreshTokens\" t JOIN \"Users\" u ON u.\"Id\" = t.\"UserId\" WHERE t.\"UserId\" = {user.UserId} AND t.\"SessionVersion\" = u.\"SessionVersion\""));
    }

    // ---------- pentest H4: partial app settings ----------

    [Fact]
    public async Task A_partial_settings_save_keeps_every_missing_field()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var full = await ApiHelpers.SaveSettingsAsync(app, admin, await app.StepUpAsync(admin), s =>
        {
            s["announcementEnabled"] = true;
            s["announcementText"] = "Wartung am Sonntag";
            s["announcementType"] = "warning";
            s["featureDebts"] = false;
        });
        Assert.Equal(HttpStatusCode.OK, full.StatusCode);

        using var client = app.Client(bearer: admin);
        var partial = await client.SendAsync(Request(HttpMethod.Put, "/api/app-settings", new { featureGoals = false }, await app.StepUpAsync(admin)), Ct);
        Assert.Equal(HttpStatusCode.OK, partial.StatusCode);

        var now = JsonNode.Parse(await client.GetStringAsync("/api/app-settings", Ct))!;
        Assert.False(now["featureGoals"]!.GetValue<bool>());
        Assert.False(now["featureDebts"]!.GetValue<bool>());
        Assert.True(now["announcementEnabled"]!.GetValue<bool>());
        Assert.Equal("Wartung am Sonntag", now["announcementText"]!.GetValue<string>());
        Assert.Equal("warning", now["announcementType"]!.GetValue<string>());

        // Validation runs on the merged result; a wrongly typed value is still refused.
        var badType = await client.SendAsync(Request(HttpMethod.Put, "/api/app-settings", new { featureGoals = "ja" }, await app.StepUpAsync(admin)), Ct);
        await badType.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed");
        var reset = await ApiHelpers.SaveSettingsAsync(app, admin, await app.StepUpAsync(admin), s =>
        {
            s["announcementEnabled"] = false; s["announcementText"] = ""; s["featureDebts"] = true; s["featureGoals"] = true;
        });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
    }

    // ---------- review MEDIUM 6 / pentest M1: SSRF via the FinTS URL ----------

    private static object Connection(string url) => new
    {
        bankName = "SSRF-Test", blzCode = 12345678, finTsUrl = url, username = TestSecrets.Value("user"), pin = TestSecrets.Value("pin"), iban = "DE89370400440532013000", accountName = "SSRF",
    };

    [Theory]
    [InlineData("https://127.0.0.1:5432/")]
    [InlineData("https://localhost/fints")]
    [InlineData("https://169.254.169.254/latest/meta-data/")]
    [InlineData("https://10.0.0.1/")]
    [InlineData("https://[::1]/")]
    [InlineData("https://0x7f000001/")]
    [InlineData("https://klarix-no-such-bank.invalid/fints")]
    public async Task Internal_and_unresolvable_FinTS_addresses_are_refused_with_one_code(string url)
    {
        PgTest.Require();
        var user = await NewUserAsync("ssrf");
        using var client = app.Client(bearer: user.Token);

        var body = await (await client.PostAsJsonAsync("/api/bank-connections", Connection(url), Ct))
            .ShouldBeErrorAsync(HttpStatusCode.BadRequest, "bank.url_not_allowed");
        Assert.Contains("nicht zulässig", body.GetProperty("message").GetString());
        Assert.Equal(0, (await (await client.GetAsync("/api/bank-connections", Ct)).JsonAsync()).GetArrayLength());
    }

    [Fact]
    public async Task A_stored_internal_address_is_refused_at_sync_and_the_code_is_stored_with_the_error()
    {
        PgTest.Require();
        var user = await NewUserAsync("ssrfsync");
        using var client = app.Client(bearer: user.Token);

        // A public IP literal passes the check without DNS and without any connection.
        var created = await client.PostAsJsonAsync("/api/bank-connections", Connection("https://193.150.166.1/fints"), Ct);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var id = (await created.JsonAsync()).GetProperty("id").GetInt32();

        // Changing it to an internal target is refused, an unchanged URL is accepted.
        var change = await client.PutAsJsonAsync($"/api/bank-connections/{id}", Connection("https://192.168.0.1/fints"), Ct);
        await change.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "bank.url_not_allowed");
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/bank-connections/{id}", Connection("https://193.150.166.1/fints"), Ct)).StatusCode);

        // Stored before the check existed (or by any other way): the sync refuses it before contacting anything.
        await app.ExecuteSqlAsync($"UPDATE \"BankConnections\" SET \"FinTsUrl\" = 'https://127.0.0.1:1/fints' WHERE \"Id\" = {id}");
        await (await client.PostAsync($"/api/bank-connections/{id}/sync", null, Ct)).ShouldBeErrorAsync(HttpStatusCode.BadRequest, "bank.url_not_allowed");

        var account = (await (await client.GetAsync("/api/bank-connections", Ct)).JsonAsync())[0].GetProperty("accounts")[0];
        Assert.Equal("bank.url_not_allowed", account.GetProperty("lastErrorCode").GetString());
        Assert.Contains("nicht zulässig", account.GetProperty("lastError").GetString());
    }
}
