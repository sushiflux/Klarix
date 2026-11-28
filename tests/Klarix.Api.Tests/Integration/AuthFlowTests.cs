using System.Net;
using System.Net.Http.Json;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Integration;

// Sign-in, lockout, rate limit, step-up re-authentication, role gating, session revocation, data isolation:
// the security building blocks working together in the real app on a throwaway PostgreSQL database.
public class AuthFlowTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int _names;
    private static string NewName(string prefix) => $"{prefix}{Interlocked.Increment(ref _names)}";

    private async Task<HttpResponseMessage> LoginAsync(string user, string password, string? ip = null)
    {
        using var client = app.Client(ip);
        return await client.PostAsJsonAsync("/api/auth/login", new { username = user, password }, Ct);
    }

    // ---------- sign-in ----------

    [Fact]
    public async Task A_wrong_password_and_an_unknown_user_look_exactly_the_same()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var real = NewName("real");
        await ApiHelpers.CreateUserAsync(app, admin, real);

        var wrongPassword = await LoginAsync(real, TestSecrets.WrongPassword());
        var unknownUser = await LoginAsync(NewName("ghost"), TestSecrets.WrongPassword());

        var a = await wrongPassword.ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.invalid_credentials");
        var b = await unknownUser.ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.invalid_credentials");
        Assert.Equal(a.GetProperty("message").GetString(), b.GetProperty("message").GetString());
    }

    [Fact]
    public async Task A_successful_login_returns_a_token_and_a_hardened_refresh_cookie()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var name = NewName("cookie");
        await ApiHelpers.CreateUserAsync(app, admin, name);

        var signedIn = await ApiHelpers.LoginAsync(app, name);

        Assert.False(string.IsNullOrEmpty(signedIn.Token));
        var cookie = ApiHelpers.CookieValue(signedIn.Response, "klarix_refresh");
        Assert.NotNull(cookie);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secure", cookie, StringComparison.OrdinalIgnoreCase);   // plain http, no proxy: the cookie must still work
        Assert.DoesNotContain(ApiHelpers.UserPassword, await signedIn.Response.Content.ReadAsStringAsync(Ct));
    }

    // ---------- lockout (AccountThrottle through the real login) ----------

    [Fact]
    public async Task Five_failed_logins_lock_the_name_for_15_minutes_even_for_a_name_that_does_not_exist()
    {
        PgTest.Require();
        var ghost = NewName("lockghost");
        var ip = KlarixApp.RandomIp();

        for (var i = 1; i < 5; i++)
            await (await LoginAsync(ghost, TestSecrets.WrongPassword(), ip)).ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.invalid_credentials");

        var fifth = await (await LoginAsync(ghost, TestSecrets.WrongPassword(), ip)).ShouldBeErrorAsync(HttpStatusCode.TooManyRequests, "auth.account_locked");
        Assert.Contains("15 Minuten", fifth.GetProperty("message").GetString());

        var sixth = await LoginAsync(ghost, TestSecrets.WrongPassword(), ip);
        await sixth.ShouldBeErrorAsync(HttpStatusCode.TooManyRequests, "auth.account_locked");
    }

    [Fact]
    public async Task A_locked_real_account_refuses_even_the_correct_password_and_other_accounts_are_unaffected()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var victim = NewName("victim");
        var bystander = NewName("bystander");
        await ApiHelpers.CreateUserAsync(app, admin, victim);
        await ApiHelpers.CreateUserAsync(app, admin, bystander);
        var ip = KlarixApp.RandomIp();

        for (var i = 0; i < 5; i++) await LoginAsync(victim, TestSecrets.WrongPassword(), ip);

        await (await LoginAsync(victim, ApiHelpers.UserPassword, ip)).ShouldBeErrorAsync(HttpStatusCode.TooManyRequests, "auth.account_locked");
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(bystander, ApiHelpers.UserPassword, ip)).StatusCode);
    }

    [Fact]
    public async Task The_lockout_name_is_case_insensitive_so_changing_the_case_does_not_reset_the_counter()
    {
        PgTest.Require();
        var name = NewName("CaseUser");
        var ip = KlarixApp.RandomIp();
        for (var i = 0; i < 4; i++) await LoginAsync(i % 2 == 0 ? name.ToUpperInvariant() : name.ToLowerInvariant(), TestSecrets.WrongPassword(), ip);

        await (await LoginAsync(name, TestSecrets.WrongPassword(), ip)).ShouldBeErrorAsync(HttpStatusCode.TooManyRequests, "auth.account_locked");
    }

    // ---------- rate limit (per client address) ----------

    [Fact]
    public async Task The_eleventh_sign_in_attempt_of_one_address_in_five_minutes_is_rate_limited_other_addresses_are_not()
    {
        PgTest.Require();
        var ip = KlarixApp.RandomIp();
        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(NewName("rl"), TestSecrets.WrongPassword(), ip)).StatusCode);

        var limited = await LoginAsync(NewName("rl"), TestSecrets.WrongPassword(), ip);
        var body = await limited.ShouldBeErrorAsync(HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.True(limited.Headers.RetryAfter?.Delta > TimeSpan.Zero, "Retry-After must tell when to try again");
        Assert.Matches("Minuten|Sekunden", body.GetProperty("message").GetString()!);

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(NewName("rl"), TestSecrets.WrongPassword(), KlarixApp.RandomIp())).StatusCode);
    }

    // ---------- step-up re-authentication ----------

    [Fact]
    public async Task Admin_actions_that_replace_other_users_data_need_a_step_up_token()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        using var client = app.Client(bearer: admin);

        var createUser = await client.PostAsJsonAsync("/api/users",
            new { username = NewName("nostep"), password = ApiHelpers.UserPassword, displayName = "x", email = "", role = "Benutzer" }, Ct);
        await createUser.ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.step_up_required");

        await (await ApiHelpers.SaveSettingsAsync(app, admin, stepUp: null)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.step_up_required");
        await (await client.PutAsJsonAsync("/api/users/1/password", new { newPassword = TestSecrets.Password() }, Ct))
            .ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.step_up_required");
        await (await client.DeleteAsync("/api/users/999", Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.step_up_required");
    }

    [Fact]
    public async Task A_wrong_password_in_step_up_is_refused_the_right_one_returns_a_five_minute_token()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        using var client = app.Client(bearer: admin);

        var wrong = await client.PostAsJsonAsync("/api/auth/step-up", new { password = TestSecrets.WrongPassword() }, Ct);
        await wrong.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "auth.step_up_failed");

        var right = await client.PostAsJsonAsync("/api/auth/step-up", new { password = KlarixApp.AdminPassword }, Ct);
        right.EnsureSuccessStatusCode();
        var body = await right.JsonAsync();
        Assert.Matches("^[0-9A-F]{64}$", body.GetProperty("stepUpToken").GetString()!);
        Assert.Equal(300, body.GetProperty("expiresInSeconds").GetInt32());
    }

    [Fact]
    public async Task Step_up_needs_a_signed_in_user()
    {
        PgTest.Require();
        using var client = app.Client();
        var response = await client.PostAsJsonAsync("/api/auth/step-up", new { password = TestSecrets.WrongPassword() }, Ct);
        await response.ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task A_valid_step_up_token_lets_the_protected_action_through()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var stepUp = await app.StepUpAsync(admin);

        var response = await ApiHelpers.SaveSettingsAsync(app, admin, stepUp);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_step_up_token_belongs_to_one_administrator_another_one_cannot_use_it()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var other = NewName("admin");
        await ApiHelpers.CreateUserAsync(app, admin, other, role: "Administrator");
        var otherToken = (await ApiHelpers.LoginAsync(app, other)).Token;
        var stolen = await app.StepUpAsync(admin);

        var response = await ApiHelpers.SaveSettingsAsync(app, otherToken, stolen);

        await response.ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.step_up_required");
    }

    [Fact]
    public async Task A_made_up_step_up_token_is_refused()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var response = await ApiHelpers.SaveSettingsAsync(app, admin, new string('A', 64));
        await response.ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.step_up_required");
    }

    [Fact]
    public async Task Logging_out_revokes_the_step_up_tokens_of_that_user()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var name = NewName("admin");
        await ApiHelpers.CreateUserAsync(app, admin, name, role: "Administrator");
        var token = (await ApiHelpers.LoginAsync(app, name)).Token;
        var stepUp = await app.StepUpAsync(token, ApiHelpers.UserPassword);
        Assert.Equal(HttpStatusCode.OK, (await ApiHelpers.SaveSettingsAsync(app, token, stepUp)).StatusCode);

        using (var client = app.Client(bearer: token))
            (await client.PostAsync("/api/auth/logout", null, Ct)).EnsureSuccessStatusCode();

        await (await ApiHelpers.SaveSettingsAsync(app, token, stepUp)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.step_up_required");
    }

    // ---------- roles ----------

    [Fact]
    public async Task A_regular_user_is_kept_out_of_the_admin_area_with_admin_required()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var name = NewName("plain");
        await ApiHelpers.CreateUserAsync(app, admin, name);
        var token = (await ApiHelpers.LoginAsync(app, name)).Token;
        using var client = app.Client(bearer: token);

        foreach (var path in new[] { "/api/users", "/api/system/info", "/api/activity-log" })
            await (await client.GetAsync(path, Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.admin_required");
        await (await client.PostAsync("/api/app-settings/flush-cache", null, Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.admin_required");

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/accounts", Ct)).StatusCode);
    }

    [Fact]
    public async Task The_role_cannot_be_raised_by_editing_the_token_claim()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var name = NewName("plain");
        await ApiHelpers.CreateUserAsync(app, admin, name);
        var token = (await ApiHelpers.LoginAsync(app, name)).Token;

        // Swap the payload for an "Administrator" claim but keep the signature: the signature check must fail.
        var parts = token.Split('.');
        var payload = System.Text.Encoding.UTF8.GetString(Base64UrlDecode(parts[1]))
            .Replace("\"Benutzer\"", "\"Administrator\"");
        var forged = parts[0] + "." + Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(payload)) + "." + parts[2];
        Assert.NotEqual(token, forged);

        using var client = app.Client(bearer: forged);
        await (await client.GetAsync("/api/users", Ct)).ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    private static byte[] Base64UrlDecode(string s) =>
        Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/').PadRight(s.Length + (4 - s.Length % 4) % 4, '='));

    private static string Base64UrlEncode(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    // ---------- session revocation ----------

    [Fact]
    public async Task Resetting_a_password_ends_the_users_existing_sessions_at_once()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var name = NewName("reset");
        var id = await ApiHelpers.CreateUserAsync(app, admin, name);
        var token = (await ApiHelpers.LoginAsync(app, name)).Token;
        using (var user = app.Client(bearer: token))
            Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/accounts", Ct)).StatusCode);

        var replacement = TestSecrets.Password();
        var stepUp = await app.StepUpAsync(admin);
        using (var adminClient = app.Client(bearer: admin))
        {
            adminClient.DefaultRequestHeaders.Add("X-Klarix-StepUp", stepUp);
            var reset = await adminClient.PutAsJsonAsync($"/api/users/{id}/password", new { newPassword = replacement }, Ct);
            Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        }

        using var again = app.Client(bearer: token);
        await (await again.GetAsync("/api/accounts", Ct)).ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.session_revoked");
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(name, replacement)).StatusCode);
    }

    [Fact]
    public async Task A_deleted_account_loses_its_session_at_once()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var name = NewName("gone");
        var id = await ApiHelpers.CreateUserAsync(app, admin, name);
        var token = (await ApiHelpers.LoginAsync(app, name)).Token;

        var stepUp = await app.StepUpAsync(admin);
        using (var adminClient = app.Client(bearer: admin))
        {
            adminClient.DefaultRequestHeaders.Add("X-Klarix-StepUp", stepUp);
            Assert.Equal(HttpStatusCode.NoContent, (await adminClient.DeleteAsync($"/api/users/{id}", Ct)).StatusCode);
        }

        using var gone = app.Client(bearer: token);
        await (await gone.GetAsync("/api/accounts", Ct)).ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.session_revoked");
    }

    // ---------- forced password change (SessionEnforcement) ----------

    [Fact]
    public async Task While_a_password_change_is_forced_the_API_is_closed_except_the_way_out()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var name = NewName("forced");
        await ApiHelpers.CreateUserAsync(app, admin, name, mustChangePassword: true);
        var token = (await ApiHelpers.LoginAsync(app, name)).Token;
        using var client = app.Client(bearer: token);

        await (await client.GetAsync("/api/accounts", Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.password_change_required");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/profile", Ct)).StatusCode);
    }

    // ---------- data isolation ----------

    [Fact]
    public async Task One_users_account_is_invisible_and_untouchable_for_another_user()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var name = NewName("other");
        await ApiHelpers.CreateUserAsync(app, admin, name);
        var other = (await ApiHelpers.LoginAsync(app, name)).Token;

        using var owner = app.Client(bearer: admin);
        var created = await owner.PostAsJsonAsync("/api/accounts", new { name = "Admins Konto", type = 0, color = "#112233" }, Ct);
        created.EnsureSuccessStatusCode();
        var accountId = (await created.JsonAsync()).GetProperty("id").GetInt32();

        using var stranger = app.Client(bearer: other);
        var list = await stranger.GetStringAsync("/api/accounts", Ct);
        Assert.DoesNotContain("Admins Konto", list);

        await (await stranger.PutAsJsonAsync($"/api/accounts/{accountId}", new { name = "Gekapert", type = 0, color = "#000000" }, Ct))
            .ShouldBeErrorAsync(HttpStatusCode.NotFound, "not_found");
        await (await stranger.DeleteAsync($"/api/accounts/{accountId}", Ct)).ShouldBeErrorAsync(HttpStatusCode.NotFound, "not_found");
        Assert.Contains("Admins Konto", await owner.GetStringAsync("/api/accounts", Ct));
    }

    [Fact]
    public async Task A_recurring_transaction_cannot_be_attached_to_another_users_account()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var name = NewName("attacker");
        await ApiHelpers.CreateUserAsync(app, admin, name);
        var attacker = (await ApiHelpers.LoginAsync(app, name)).Token;

        using var owner = app.Client(bearer: admin);
        var created = await owner.PostAsJsonAsync("/api/accounts", new { name = "Fremdes Konto", type = 0, color = "#112233" }, Ct);
        var foreignAccountId = (await created.JsonAsync()).GetProperty("id").GetInt32();

        using var client = app.Client(bearer: attacker);
        var response = await client.PostAsJsonAsync("/api/recurring-transactions",
            new { description = "Einschleusen", amount = 5, type = "Expense", accountId = foreignAccountId, dayOfMonth = 3 }, Ct);

        await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "reference.not_owned");
        Assert.DoesNotContain("Einschleusen", await owner.GetStringAsync("/api/recurring-transactions", Ct));
    }
}
