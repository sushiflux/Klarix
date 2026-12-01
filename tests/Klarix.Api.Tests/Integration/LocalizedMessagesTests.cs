using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Integration;

// The texts of API answers follow the Accept-Language header of the request ("de" or "en"); a missing
// or other language gives German, which is what the API always answered. The error codes never change.
// One sample per area, each in both languages. All names and numbers are invented.
public class LocalizedMessagesTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static int _names;
    private static string NewName(string prefix) => $"{prefix}{Interlocked.Increment(ref _names)}";

    private HttpClient Client(string? language, string? bearer = null, string? remoteIp = null)
    {
        var client = app.Client(remoteIp, bearer: bearer);
        if (language is not null) client.DefaultRequestHeaders.Add("Accept-Language", language);
        return client;
    }

    private static string Message(JsonElement error) => error.GetProperty("message").GetString()!;
    private static string Field(JsonElement error, string name) => error.GetProperty("fields").GetProperty(name).GetString()!;

    private async Task<string> NewUserTokenAsync(string prefix)
    {
        var admin = await app.AdminTokenAsync();
        var name = NewName(prefix);
        await ApiHelpers.CreateUserAsync(app, admin, name);
        return (await ApiHelpers.LoginAsync(app, name)).Token;
    }

    // ---------- the language choice itself ----------

    [Theory]
    [InlineData(null, "Diese API-Adresse gibt es nicht.", "de")]                    // no header: German, as before
    [InlineData("de", "Diese API-Adresse gibt es nicht.", "de")]
    [InlineData("en", "This API address does not exist.", "en")]
    [InlineData("en-US,en;q=0.9,de;q=0.8", "This API address does not exist.", "en")]  // a browser's own header
    [InlineData("fr-FR,fr;q=0.9", "Diese API-Adresse gibt es nicht.", "de")]        // unsupported: German
    [InlineData("klingon", "Diese API-Adresse gibt es nicht.", "de")]               // garbage: German
    public async Task The_language_follows_the_header_and_German_is_the_fallback(string? header, string expectedMessage, string expectedLanguage)
    {
        PgTest.Require();
        using var client = Client(header);

        var response = await client.GetAsync("/api/does-not-exist", Ct);

        var error = await response.ShouldBeErrorAsync(HttpStatusCode.NotFound, "not_found");   // the code is the same in every language
        Assert.Equal(expectedMessage, Message(error));
        Assert.Equal(expectedLanguage, response.Content.Headers.ContentLanguage.Single());
        Assert.Contains("Accept-Language", response.Headers.Vary);
    }

    // ---------- sign-in and two-factor ----------

    [Theory]
    [InlineData(null, "Benutzername oder Passwort falsch.")]
    [InlineData("en", "User name or password is wrong.")]
    public async Task A_wrong_password_is_reported_in_the_asked_language(string? language, string expected)
    {
        PgTest.Require();
        using var client = Client(language);

        var response = await client.PostAsJsonAsync("/api/auth/login", new { username = NewName("nobody"), password = TestSecrets.WrongPassword() }, Ct);

        Assert.Equal(expected, Message(await response.ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.invalid_credentials")));
    }

    [Theory]
    [InlineData(null, "Zu viele fehlgeschlagene Versuche für dieses Konto. Bitte in 15 Minuten erneut versuchen.")]
    [InlineData("en", "Too many failed attempts for this account. Please try again in 15 minutes.")]
    public async Task A_lockout_names_the_time_in_the_asked_language(string? language, string expected)
    {
        PgTest.Require();
        var ghost = NewName("lockedghost");
        using var client = Client(language, remoteIp: KlarixApp.RandomIp());

        HttpResponseMessage? last = null;
        for (var i = 0; i < 5; i++)
            last = await client.PostAsJsonAsync("/api/auth/login", new { username = ghost, password = TestSecrets.WrongPassword() }, Ct);

        Assert.Equal(expected, Message(await last!.ShouldBeErrorAsync(HttpStatusCode.TooManyRequests, "auth.account_locked")));
    }

    [Theory]
    [InlineData(null, "Anmeldevorgang abgelaufen. Bitte melde dich erneut an.")]
    [InlineData("en", "The sign-in has timed out. Please sign in again.")]
    public async Task A_second_factor_step_without_a_sign_in_is_reported_in_the_asked_language(string? language, string expected)
    {
        PgTest.Require();
        using var client = Client(language);

        var response = await client.PostAsJsonAsync("/api/auth/login/verify-2fa", new { twoFactorToken = "unknown", code = "123456" }, Ct);

        Assert.Equal(expected, Message(await response.ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.two_factor_session_expired")));
    }

    [Theory]
    [InlineData(null, "Passwort ist falsch.")]
    [InlineData("en", "The password is wrong.")]
    public async Task A_failed_step_up_is_reported_in_the_asked_language(string? language, string expected)
    {
        PgTest.Require();
        var token = await NewUserTokenAsync("stepup");
        using var client = Client(language, token);

        var response = await client.PostAsJsonAsync("/api/auth/step-up", new { password = TestSecrets.WrongPassword() }, Ct);

        Assert.Equal(expected, Message(await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "auth.step_up_failed")));
    }

    [Theory]
    [InlineData(null, "Bitte melde dich an.")]
    [InlineData("en", "Please sign in.")]
    public async Task A_missing_sign_in_is_reported_in_the_asked_language(string? language, string expected)
    {
        PgTest.Require();
        using var client = Client(language);

        var response = await client.GetAsync("/api/accounts", Ct);

        Assert.Equal(expected, Message(await response.ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated")));
    }

    [Theory]
    [InlineData(null, "Benutzername darf nur Buchstaben, Ziffern und . _ - @ enthalten.")]
    [InlineData("en", "Only letters, digits and . _ - @ are allowed in the user name.")]
    public async Task The_hint_for_the_user_name_rule_is_written_in_the_asked_language(string? language, string expected)
    {
        PgTest.Require();
        using var client = Client(language);

        var rules = await (await client.GetAsync("/api/auth/rules", Ct)).JsonAsync();

        Assert.Equal(expected, rules.GetProperty("username").GetProperty("patternMessage").GetString());
    }

    // ---------- validation ----------

    [Theory]
    [InlineData(null, "Pflichtfeld.", "Das gewählte Konto (Id 999999) wurde nicht gefunden oder gehört nicht zu dir.", "Einige Eingaben sind ungültig. Die Hinweise stehen bei den jeweiligen Feldern.")]
    [InlineData("en", "Required.", "The selected account (Id 999999) was not found or does not belong to you.", "Some entries are invalid. The notes are shown at the respective fields.")]
    public async Task Field_messages_and_the_summary_follow_the_asked_language(string? language, string required, string foreignAccount, string summary)
    {
        PgTest.Require();
        var token = await NewUserTokenAsync("fields");
        using var client = Client(language, token);

        var response = await client.PostAsJsonAsync("/api/goals",
            new { name = "", targetAmount = 500, currentAmount = 0, deadline = (string?)null, color = "#112233", icon = "savings", notes = "", accountId = 999_999 }, Ct);

        var error = await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed");
        Assert.Equal(summary, Message(error));
        Assert.Equal(required, Field(error, "name"));
        Assert.Equal(foreignAccount, Field(error, "accountId"));
    }

    [Fact]
    public async Task The_account_field_text_the_frontend_reserves_room_for_reads_exactly_like_this_in_English()
    {
        PgTest.Require();
        var token = await NewUserTokenAsync("exact");
        using var client = Client("en", token);

        var response = await client.PostAsJsonAsync("/api/debts",
            new { name = "Kredit", originalAmount = 1000, remainingAmount = 800, interestRate = 3.5, monthlyPayment = 50, startDate = "2025-03-01", notes = "", color = "#445566", lenderId = (int?)null, accountId = 424_242 }, Ct);

        var error = await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed");
        Assert.Equal("The selected account (Id 424242) was not found or does not belong to you.", Field(error, "accountId"));
    }

    [Theory]
    [InlineData(null, "Höchstens 256 Zeichen erlaubt.")]
    [InlineData("en", "At most 256 characters allowed.")]
    public async Task The_limit_of_a_validation_attribute_is_reported_in_the_asked_language(string? language, string expected)
    {
        PgTest.Require();
        using var client = Client(language);

        var response = await client.PostAsJsonAsync("/api/auth/login", new { username = new string('a', 300), password = "x" }, Ct);

        var error = await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed");
        Assert.Equal(expected, Field(error, "username"));
    }

    [Theory]
    [InlineData(null, "Die Anfrage enthält kein gültiges JSON.")]
    [InlineData("en", "The request does not contain valid JSON.")]
    public async Task A_body_that_is_not_json_is_reported_in_the_asked_language(string? language, string expected)
    {
        PgTest.Require();
        using var client = Client(language);

        var response = await client.PostAsync("/api/auth/login", new StringContent("{ not json", Encoding.UTF8, "application/json"), Ct);

        var error = await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed");
        Assert.Equal(expected, Message(error));   // a single body-level problem is the message itself
    }

    // ---------- setup (first administrator) ----------

    [Theory]
    [InlineData(null, "Setup-Code ist falsch. Er steht in der Datei setup-code.txt im Datenordner auf dem Server, bei Docker und Unraid auch im Container-Log.")]
    [InlineData("en", "The setup code is wrong. It is in the file setup-code.txt in the data folder on the server, and with Docker and Unraid also in the container log.")]
    public async Task A_wrong_setup_code_is_reported_in_the_asked_language(string? language, string expected)
    {
        PgTest.Require();
        await using var fresh = new FreshInstance();
        await fresh.InitializeAsync();
        using var client = fresh.Client();
        if (language is not null) client.DefaultRequestHeaders.Add("Accept-Language", language);

        var response = await client.PostAsJsonAsync("/api/auth/setup",
            new { username = "first-admin", password = KlarixApp.AdminPassword, displayName = "First", setupCode = "AAAA-BBBB-CCCC-DDDD-EEEE-FFFF-GGGG-HHHH" }, Ct);

        Assert.Equal(expected, Message(await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "setup.code_invalid")));
    }

    private sealed class FreshInstance : IAsyncDisposable
    {
        private readonly DefaultApp _app = new();
        public ValueTask InitializeAsync() => _app.InitializeAsync();
        public HttpClient Client() => _app.Client();
        public ValueTask DisposeAsync() => _app.DisposeAsync();
    }

    // ---------- users, password policy ----------

    private async Task<HttpResponseMessage> CreateUserAsync(string? language, string username, string password)
    {
        var admin = await app.AdminTokenAsync();
        using var client = Client(language, admin);
        client.DefaultRequestHeaders.Add("X-Klarix-StepUp", await app.StepUpAsync(admin));
        return await client.PostAsJsonAsync("/api/users", new { username, password, displayName = username, email = "", role = "Benutzer" }, Ct);
    }

    [Theory]
    [InlineData(null, "Passwort muss mindestens 8 Zeichen lang sein.")]
    [InlineData("en", "The password must be at least 8 characters long.")]
    public async Task The_password_policy_is_reported_in_the_asked_language(string? language, string expected)
    {
        PgTest.Require();

        var response = await CreateUserAsync(language, NewName("policy"), "kurz");

        Assert.Equal(expected, Message(await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "password.policy")));
    }

    [Theory]
    [InlineData(null, "Benutzername darf nicht Buchstaben aus verschiedenen Schriften mischen (z. B. lateinische und kyrillische oder griechische Buchstaben), weil sie sich zum Verwechseln ähnlich sehen können.")]
    [InlineData("en", "The user name must not mix letters from different scripts (e.g. Latin and Cyrillic or Greek letters), because they can look confusingly alike.")]
    public async Task The_mixed_script_rule_reads_exactly_like_this_in_both_languages(string? language, string expected)
    {
        PgTest.Require();

        var response = await CreateUserAsync(language, "paуl", TestSecrets.Password());   // Latin "pa", Cyrillic "у", Latin "l"

        Assert.Equal(expected, Message(await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "user.username_mixed_scripts")));
    }

    [Theory]
    [InlineData(null, "Du kannst dein eigenes Konto nicht löschen.")]
    [InlineData("en", "You cannot delete your own account.")]
    public async Task An_administration_error_is_reported_in_the_asked_language(string? language, string expected)
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var self = await ApiHelpers.LoginAsync(app, KlarixApp.AdminUser, KlarixApp.AdminPassword);
        using var client = Client(language, admin);
        client.DefaultRequestHeaders.Add("X-Klarix-StepUp", await app.StepUpAsync(admin));

        var response = await client.DeleteAsync($"/api/users/{self.UserId}", Ct);

        Assert.Equal(expected, Message(await response.ShouldBeErrorAsync(HttpStatusCode.Conflict, "user.self_delete")));
    }

    [Theory]
    [InlineData(null, "Transaktion 9999999 nicht gefunden.")]
    [InlineData("en", "Transaction 9999999 not found.")]
    public async Task A_not_found_text_with_a_value_is_reported_in_the_asked_language(string? language, string expected)
    {
        PgTest.Require();
        var token = await NewUserTokenAsync("notfound");
        using var client = Client(language, token);

        var response = await client.DeleteAsync("/api/transactions/9999999", Ct);

        Assert.Equal(expected, Message(await response.ShouldBeErrorAsync(HttpStatusCode.NotFound, "not_found")));
    }

    // ---------- bank connections ----------

    [Theory]
    [InlineData(null, "Die FinTS-Adresse muss eine vollständige https://-Adresse sein.")]
    [InlineData("en", "The FinTS address must be a complete https:// address.")]
    public async Task A_bank_address_error_is_reported_in_the_asked_language(string? language, string expected)
    {
        PgTest.Require();
        var token = await NewUserTokenAsync("bankurl");
        using var client = Client(language, token);

        var response = await client.PostAsJsonAsync("/api/bank-connections",
            new { bankName = "Testbank", blzCode = 10000000, finTsUrl = "http://bank.example/hbci", username = "u", pin = "p" }, Ct);

        Assert.Equal(expected, Message(await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed")));
    }

    [Fact]
    public async Task The_last_bank_failure_is_stored_in_both_languages_and_listed_in_the_language_of_the_request()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var name = NewName("bankerr");
        var userId = await ApiHelpers.CreateUserAsync(app, admin, name);
        var token = (await ApiHelpers.LoginAsync(app, name)).Token;

        async Task<long> AddConnectionAsync(string bank, string? english)
        {
            var connectionId = (int)(await app.ScalarAsync(
                $"INSERT INTO \"BankConnections\" (\"UserId\", \"BankName\", \"BlzCode\", \"FinTsUrl\", \"EncryptedUsername\", \"EncryptedPin\", \"CreatedAt\") " +
                $"VALUES ({userId}, '{bank}', 10000000, 'https://bank.example/hbci', 'x', 'x', now()) RETURNING \"Id\""))!;
            var englishSql = english is null ? "NULL" : $"'{english}'";
            await app.ExecuteSqlAsync(
                $"INSERT INTO \"BankConnectionAccounts\" (\"BankConnectionId\", \"BankAccountNumber\", \"SyncStatus\", \"LastError\", \"LastErrorEn\", \"LastErrorCode\", \"LastImportedCount\", \"IsActive\", \"CreatedAt\") " +
                $"VALUES ({connectionId}, '', 3, 'Der Bank-Server antwortet nicht.', {englishSql}, 'bank.timeout', 0, true, now())");
            return connectionId;
        }

        await AddConnectionAsync("Testbank A", "The bank server does not answer.");
        await AddConnectionAsync("Testbank B", null);   // stored before the English text existed

        async Task<Dictionary<string, string>> ListAsync(string? language)
        {
            using var client = Client(language, token);
            var list = await (await client.GetAsync("/api/bank-connections", Ct)).JsonAsync();
            return list.EnumerateArray().ToDictionary(
                c => c.GetProperty("bankName").GetString()!,
                c => c.GetProperty("accounts")[0].GetProperty("lastError").GetString()!);
        }

        var german = await ListAsync(null);
        Assert.Equal("Der Bank-Server antwortet nicht.", german["Testbank A"]);
        Assert.Equal("Der Bank-Server antwortet nicht.", german["Testbank B"]);

        var english = await ListAsync("en");
        Assert.Equal("The bank server does not answer.", english["Testbank A"]);
        Assert.Equal("Der Bank-Server antwortet nicht.", english["Testbank B"]);   // older failure: stays German
    }

    // ---------- administration: settings, modules, maintenance ----------

    private async Task<HttpResponseMessage> SaveSettingsAsync(string? language, Action<JsonObject> change)
    {
        var admin = await app.AdminTokenAsync();
        using var client = Client(language, admin);
        var current = JsonNode.Parse(await client.GetStringAsync("/api/app-settings", Ct))!.AsObject();
        change(current);
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/app-settings") { Content = JsonContent.Create(current) };
        request.Headers.Add("X-Klarix-StepUp", await app.StepUpAsync(admin));
        return await client.SendAsync(request, Ct);
    }

    [Theory]
    [InlineData(null, "Einige Einstellungen sind ungültig. Die Hinweise stehen bei den jeweiligen Feldern.", "Erlaubt sind: info, warning, error.")]
    [InlineData("en", "Some settings are invalid. The notes are shown at the respective fields.", "Allowed values: info, warning, error.")]
    public async Task Invalid_settings_are_reported_in_the_asked_language(string? language, string summary, string allowed)
    {
        PgTest.Require();

        var response = await SaveSettingsAsync(language, s => s["announcementType"] = "bogus");

        var error = await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed");
        Assert.Equal(summary, Message(error));
        Assert.Equal(allowed, Field(error, "announcementType"));
    }

    [Theory]
    [InlineData(null, "„Sparziele“ ist vom Administrator deaktiviert.")]
    [InlineData("en", "\"Savings goals\" has been disabled by the administrator.")]
    public async Task A_switched_off_module_is_reported_in_the_asked_language(string? language, string expected)
    {
        PgTest.Require();
        var user = await NewUserTokenAsync("module");
        (await SaveSettingsAsync(null, s => s["featureGoals"] = false)).EnsureSuccessStatusCode();
        try
        {
            using var client = Client(language, user);
            var response = await client.GetAsync("/api/goals", Ct);
            Assert.Equal(expected, Message(await response.ShouldBeErrorAsync(HttpStatusCode.Forbidden, "feature.disabled")));
        }
        finally
        {
            (await SaveSettingsAsync(null, s => s["featureGoals"] = true)).EnsureSuccessStatusCode();
        }
    }

    [Theory]
    [InlineData(null, "", "Klarix wird gerade gewartet. Bitte versuche es in einigen Minuten erneut.")]
    [InlineData("en", "", "Klarix is currently under maintenance. Please try again in a few minutes.")]
    // The notice an administrator wrote is shown as written, whatever the language.
    [InlineData(null, "Wartung bis 18 Uhr.", "Wartung bis 18 Uhr.")]
    [InlineData("en", "Wartung bis 18 Uhr.", "Wartung bis 18 Uhr.")]
    public async Task The_maintenance_notice_is_written_in_the_asked_language_unless_an_administrator_wrote_it(string? language, string custom, string expected)
    {
        PgTest.Require();
        var user = await NewUserTokenAsync("maintenance");
        (await SaveSettingsAsync(null, s => { s["maintenanceEnabled"] = true; s["maintenanceMessage"] = custom; })).EnsureSuccessStatusCode();
        try
        {
            using var client = Client(language, user);
            var response = await client.GetAsync("/api/accounts", Ct);
            Assert.Equal(expected, Message(await response.ShouldBeErrorAsync(HttpStatusCode.ServiceUnavailable, "maintenance")));
        }
        finally
        {
            (await SaveSettingsAsync(null, s => { s["maintenanceEnabled"] = false; s["maintenanceMessage"] = ""; })).EnsureSuccessStatusCode();
        }
    }
}
