using System.Net;
using System.Net.Http.Json;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Integration;

// Look-alike user names over HTTP: creating, signing in, the rules endpoint and the first-run setup.
public sealed class UsernameLookAlikeApiTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<HttpResponseMessage> CreateAsync(string adminToken, string username)
    {
        var stepUp = await app.StepUpAsync(adminToken);
        using var client = app.Client(bearer: adminToken);
        client.DefaultRequestHeaders.Add("X-Klarix-StepUp", stepUp);
        return await client.PostAsJsonAsync("/api/users",
            new { username, password = ApiHelpers.UserPassword, displayName = "Test", email = "", role = "Benutzer", mustChangePassword = false }, Ct);
    }

    [Fact]
    public async Task A_fullwidth_look_alike_of_an_existing_name_is_a_conflict()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        await ApiHelpers.CreateUserAsync(app, admin, "pt-bert");

        await (await CreateAsync(admin, "ｐｔ-bert")).ShouldBeErrorAsync(HttpStatusCode.Conflict, "user.username_taken");
        await (await CreateAsync(admin, "ＰＴ-ＢＥＲＴ")).ShouldBeErrorAsync(HttpStatusCode.Conflict, "user.username_taken");
        await (await CreateAsync(admin, "PT-Bert")).ShouldBeErrorAsync(HttpStatusCode.Conflict, "user.username_taken");
        await (await CreateAsync(admin, "  pt-bert  ")).ShouldBeErrorAsync(HttpStatusCode.Conflict, "user.username_taken");

        Assert.Equal(1L, await app.ScalarAsync("SELECT COUNT(*) FROM \"Users\" WHERE \"NormalizedUsername\" = 'PT-BERT'"));
    }

    [Fact]
    public async Task A_name_typed_in_fullwidth_is_stored_in_its_plain_form()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();

        var response = await CreateAsync(admin, "ｑｕｉｎｎ.ｗｉｄｅ");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("quinn.wide", (await response.JsonAsync()).GetProperty("username").GetString());
        Assert.Equal("QUINN.WIDE", await app.ScalarAsync("SELECT \"NormalizedUsername\" FROM \"Users\" WHERE \"Username\" = 'quinn.wide'"));
        // And the plain spelling is now taken.
        await (await CreateAsync(admin, "quinn.wide")).ShouldBeErrorAsync(HttpStatusCode.Conflict, "user.username_taken");
    }

    [Theory]
    [InlineData("pаul-mixed")]    // Latin + Cyrillic a
    [InlineData("alphaα")]        // Latin + Greek alpha
    public async Task Letters_of_mixed_scripts_are_refused_with_the_dedicated_code(string username)
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();

        var response = await CreateAsync(admin, username);

        var body = await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "user.username_mixed_scripts");
        Assert.Contains("Schriften", body.GetProperty("message").GetString());
        Assert.Equal(0L, await app.ScalarAsync($"SELECT COUNT(*) FROM \"Users\" WHERE \"Username\" = '{username}'"));
    }

    [Theory]
    [InlineData("Jürgen.Müller-2")]
    [InlineData("anna.schmidt99")]
    [InlineData("Straße")]
    [InlineData("Иван-Петров")]
    public async Task Normal_names_with_umlauts_digits_and_dots_still_work(string username)
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();

        var response = await CreateAsync(admin, username);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(username, (await response.JsonAsync()).GetProperty("username").GetString());
        var signedIn = await ApiHelpers.LoginAsync(app, username);
        Assert.False(string.IsNullOrEmpty(signedIn.Token));
    }

    [Fact]
    public async Task Signing_in_with_the_fullwidth_form_signs_in_to_the_plain_account()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var id = await ApiHelpers.CreateUserAsync(app, admin, "login-clara");

        var viaFullwidth = await ApiHelpers.LoginAsync(app, "ｌｏｇｉｎ-ｃｌａｒａ");
        var viaUpper = await ApiHelpers.LoginAsync(app, "LOGIN-CLARA");

        Assert.Equal(id, viaFullwidth.UserId);
        Assert.Equal(id, viaUpper.UserId);
    }

    [Fact]
    public async Task Failed_attempts_in_different_spellings_count_against_the_same_account()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        await ApiHelpers.CreateUserAsync(app, admin, "lock-dora");

        // Alternating spellings must not dodge the lockout: they share one throttle key.
        HttpResponseMessage last = null!;
        foreach (var spelling in new[] { "lock-dora", "ｌｏｃｋ-ｄｏｒａ", "LOCK-DORA", "ｌｏｃｋ-ｄｏｒａ", "lock-dora", "ｌｏｃｋ-ｄｏｒａ" })
        {
            using var client = app.Client();
            last = await client.PostAsJsonAsync("/api/auth/login", new { username = spelling, password = TestSecrets.WrongPassword() }, Ct);
        }

        await last.ShouldBeErrorAsync(HttpStatusCode.TooManyRequests, "auth.account_locked");
    }

    [Fact]
    public async Task The_rules_endpoint_tells_the_client_to_normalize_and_stays_consistent_with_the_server()
    {
        PgTest.Require();
        using var client = app.Client();
        var rules = (await (await client.GetAsync("/api/auth/rules", Ct)).JsonAsync()).GetProperty("username");

        Assert.Equal("NFKC", rules.GetProperty("normalization").GetString());
        Assert.Equal(FieldRules.UsernamePatternClient, rules.GetProperty("pattern").GetString());
        Assert.Equal(FieldRules.UsernameMaxLength, rules.GetProperty("maxLength").GetInt32());
        // Whatever the server accepts matches the pattern once the client has normalized the input.
        var pattern = new System.Text.RegularExpressions.Regex(rules.GetProperty("pattern").GetString()!);
        foreach (var typed in new[] { "ｐｔ-bert", "Müller", "ｕｓｅｒ＠ｈｏｍｅ" })
        {
            Assert.Null(FieldRules.CheckUsername(typed));
            Assert.Matches(pattern, FieldRules.CanonicalUsername(typed));
        }
    }

    // Pentest N1: the look-alikes that got past the first rule.
    [Fact]
    public async Task Look_alikes_that_passed_the_first_rule_are_refused_or_conflict()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        await ApiHelpers.CreateUserAsync(app, admin, "pt-carla");
        await ApiHelpers.CreateUserAsync(app, admin, "pt-dirk");
        await ApiHelpers.CreateUserAsync(app, admin, "0815");

        await (await CreateAsync(admin, "pt-cɑrla")).ShouldBeErrorAsync(HttpStatusCode.BadRequest, "user.username_mixed_scripts");
        await (await CreateAsync(admin, "pt-dırk")).ShouldBeErrorAsync(HttpStatusCode.Conflict, "user.username_taken");
        await (await CreateAsync(admin, "0815\u3164")).ShouldBeErrorAsync(HttpStatusCode.BadRequest, "user.username_invalid");
        await (await CreateAsync(admin, "\u1160")).ShouldBeErrorAsync(HttpStatusCode.BadRequest, "user.username_invalid");
    }
}

// The first administrator goes through the same rules (a fresh, unclaimed instance per test).
public sealed class SetupUsernameTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly DefaultApp _app = new();
    public ValueTask InitializeAsync() => _app.InitializeAsync();
    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private string Code => File.ReadAllText(Path.Combine(_app.DataPath, SetupCodeService.FileName)).Trim();

    private async Task<HttpResponseMessage> SetupAsync(string username)
    {
        using var client = _app.Client();
        return await client.PostAsJsonAsync("/api/auth/setup",
            new { username, password = KlarixApp.AdminPassword, displayName = "", setupCode = Code }, Ct);
    }

    [Fact]
    public async Task A_mixed_script_name_is_refused_and_the_setup_code_stays_usable()
    {
        PgTest.Require();

        await (await SetupAsync("rоot")).ShouldBeErrorAsync(HttpStatusCode.BadRequest, "user.username_mixed_scripts");   // Cyrillic o

        Assert.True(File.Exists(Path.Combine(_app.DataPath, SetupCodeService.FileName)));
        Assert.Equal(HttpStatusCode.OK, (await SetupAsync("root")).StatusCode);
    }

    [Fact]
    public async Task The_first_administrator_is_stored_under_the_normalized_name()
    {
        PgTest.Require();

        var response = await SetupAsync("ｒｏｏｔ-ａｄｍｉｎ");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("root-admin", (await response.JsonAsync()).GetProperty("username").GetString());
        Assert.Equal("ROOT-ADMIN", await _app.ScalarAsync("SELECT \"NormalizedUsername\" FROM \"Users\""));
        Assert.Equal("root-admin", await _app.ScalarAsync("SELECT \"DisplayName\" FROM \"Users\""));   // empty display name falls back to the plain name
    }
}
