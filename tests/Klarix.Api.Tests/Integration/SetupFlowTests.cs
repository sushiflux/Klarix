using System.Net;
using System.Net.Http.Json;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Integration;

// First-run setup: only whoever can read the code file in the data folder may create the first
// administrator. Every test starts a fresh, still unclaimed instance of its own.
public sealed class SetupFlowTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly DefaultApp _app = new();

    public ValueTask InitializeAsync() => _app.InitializeAsync();
    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private string CodeFile => Path.Combine(_app.DataPath, SetupCodeService.FileName);
    private string Code => File.ReadAllText(CodeFile).Trim();

    private async Task<HttpResponseMessage> PostSetup(string code, string? password = null, string? ip = null)
    {
        using var client = _app.Client(ip);
        return await client.PostAsJsonAsync("/api/auth/setup",
            new { username = "first-admin", password = password ?? KlarixApp.AdminPassword, displayName = "First", setupCode = code }, Ct);
    }

    [Fact]
    public async Task A_fresh_instance_writes_the_code_file_and_reports_setup_as_required()
    {
        PgTest.Require();
        Assert.True(File.Exists(CodeFile));
        Assert.Matches("^[A-Z2-7]{4}(-[A-Z2-7]{4}){7}$", Code);

        using var client = _app.Client();
        var status = await (await client.GetAsync("/api/auth/setup-required", Ct)).JsonAsync();
        Assert.True(status.GetProperty("required").GetBoolean());
        Assert.Equal("setup-code.txt", status.GetProperty("codeFile").GetString());
    }

    [Fact]
    public async Task A_wrong_code_is_refused_and_does_not_burn_the_real_one()
    {
        PgTest.Require();
        var real = Code;

        var response = await PostSetup("AAAA-BBBB-CCCC-DDDD-EEEE-FFFF-GGGG-HHHH");

        var body = await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "setup.code_invalid");
        // Accurate on every platform: under IIS the console log goes nowhere, so the file comes first.
        Assert.Equal(
            "Setup-Code ist falsch. Er steht in der Datei setup-code.txt im Datenordner auf dem Server, bei Docker und Unraid auch im Container-Log.",
            body.GetProperty("message").GetString());
        Assert.DoesNotContain(_app.DataPath, body.GetRawText());   // the server path stays out of the response
        Assert.DoesNotContain(real, body.GetRawText());
        Assert.True(File.Exists(CodeFile));
        Assert.Equal(real, Code);
    }

    [Fact]
    public async Task No_administrator_is_created_by_a_wrong_code_so_the_instance_stays_unclaimed()
    {
        PgTest.Require();
        await PostSetup("not-the-code");
        await PostSetup("");

        using var client = _app.Client();
        var status = await (await client.GetAsync("/api/auth/setup-required", Ct)).JsonAsync();
        Assert.True(status.GetProperty("required").GetBoolean());
    }

    [Fact]
    public async Task The_right_code_creates_the_first_administrator_and_is_used_up()
    {
        PgTest.Require();
        var code = Code;

        var response = await PostSetup(code.ToLowerInvariant().Replace("-", ""));   // typed from the file, grouping ignored

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.JsonAsync();
        Assert.Equal("Administrator", body.GetProperty("role").GetString());
        Assert.False(string.IsNullOrEmpty(body.GetProperty("token").GetString()));
        Assert.NotNull(ApiHelpers.CookieValue(response, "klarix_refresh"));
        Assert.False(File.Exists(CodeFile), "the code file must be deleted after the setup");

        // The same code, or any other, no longer works: the instance is claimed.
        await (await PostSetup(code, ip: KlarixApp.RandomIp())).ShouldBeErrorAsync(HttpStatusCode.Conflict, "setup.already_done");

        using var client = _app.Client();
        var status = await (await client.GetAsync("/api/auth/setup-required", Ct)).JsonAsync();
        Assert.False(status.GetProperty("required").GetBoolean());
        Assert.False(status.TryGetProperty("codeFile", out var file) && file.ValueKind == System.Text.Json.JsonValueKind.String);

        var login = await client.PostAsJsonAsync("/api/auth/login", new { username = "first-admin", password = KlarixApp.AdminPassword }, Ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task A_weak_password_is_refused_without_using_up_the_code()
    {
        PgTest.Require();
        var code = Code;

        var response = await PostSetup(code, password: TestSecrets.TooShortPassword());

        await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "password.policy");
        Assert.True(File.Exists(CodeFile));
        Assert.Equal(HttpStatusCode.OK, (await PostSetup(code, ip: KlarixApp.RandomIp())).StatusCode);
    }

    [Fact]
    public async Task Two_simultaneous_setups_with_the_right_code_create_exactly_one_administrator()
    {
        PgTest.Require();
        var code = Code;

        var responses = await Task.WhenAll(
            PostSetup(code, ip: KlarixApp.RandomIp()),
            PostSetup(code, ip: KlarixApp.RandomIp()));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order().ToArray());
        var loser = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal("setup.already_done", (await loser.JsonAsync()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_missing_code_file_answers_503_with_instructions_instead_of_letting_anyone_in()
    {
        PgTest.Require();
        var code = Code;
        File.Delete(CodeFile);

        var response = await PostSetup(code);

        var body = await response.ShouldBeErrorAsync(HttpStatusCode.ServiceUnavailable, "setup.code_unavailable");
        Assert.Contains("setup-code.txt", body.GetProperty("message").GetString());
    }
}
