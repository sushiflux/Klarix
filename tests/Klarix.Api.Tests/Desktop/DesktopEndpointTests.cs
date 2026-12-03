using System.Net;
using System.Net.Http.Json;
using Klarix.Api.Desktop;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Desktop;

// The program endpoints (/api/desktop) against the fake program, and the server-only endpoints that do not exist here.
[Collection(DesktopCollection.Name)]
public sealed class DesktopEndpointTests(DesktopEndpointTests.App app) : IClassFixture<DesktopEndpointTests.App>
{
    public sealed class App : DesktopApp;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_program_settings_name_the_folders_the_channel_autostart_and_update_support()
    {
        app.Host.UpdateSupport = DesktopUpdateSupport.NotInstalled;
        using var client = app.Client(await app.AdminTokenAsync());

        var body = await (await client.GetAsync("/api/desktop", Ct)).JsonAsync();
        var program = body.GetProperty("program");
        Assert.Equal(app.DataPath, program.GetProperty("dataFolder").GetString());
        Assert.Equal(Path.Combine(app.DataPath, "logs"), program.GetProperty("logFolder").GetString());
        Assert.Equal("nightly", program.GetProperty("installationChannel").GetString());
        Assert.False(program.GetProperty("autostart").GetProperty("enabled").GetBoolean());
        Assert.False(program.GetProperty("autostart").GetProperty("blockedByWindows").GetBoolean());
        Assert.False(program.GetProperty("updates").GetProperty("supported").GetBoolean());
        Assert.Equal("not-installed", program.GetProperty("updates").GetProperty("unsupportedReason").GetString());
    }

    [Fact]
    public async Task Autostart_is_switched_through_the_program_and_logged()
    {
        using var client = app.Client(await app.AdminTokenAsync());

        var on = await client.PutAsJsonAsync("/api/desktop/autostart", new { enabled = true }, Ct);
        Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        Assert.True((await on.JsonAsync()).GetProperty("enabled").GetBoolean());
        Assert.True(app.Host.GetAutostart().Enabled);

        app.Host.BlockedByWindows = true;
        var blocked = await (await client.PutAsJsonAsync("/api/desktop/autostart", new { enabled = true }, Ct)).JsonAsync();
        Assert.True(blocked.GetProperty("blockedByWindows").GetBoolean());
        app.Host.BlockedByWindows = false;

        var off = await client.PutAsJsonAsync("/api/desktop/autostart", new { enabled = false }, Ct);
        Assert.False((await off.JsonAsync()).GetProperty("enabled").GetBoolean());

        var log = await (await client.GetAsync("/api/activity-log?action=SettingsSaved&pageSize=50", Ct)).Content.ReadAsStringAsync(Ct);
        Assert.Contains("Mit Windows starten: ein", log);
        Assert.Contains("Mit Windows starten: aus", log);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"enabled":null}""")]
    [InlineData("""{"enabled":"yes"}""")]
    public async Task Autostart_needs_a_boolean(string json)
    {
        using var client = app.Client(await app.AdminTokenAsync());
        var response = await client.PutAsync("/api/desktop/autostart", new StringContent(json, System.Text.Encoding.UTF8, "application/json"), Ct);
        await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
    }

    [Theory]
    [InlineData("data", DesktopTarget.DataFolder)]
    [InlineData("logs", DesktopTarget.LogFolder)]
    [InlineData("backups", DesktopTarget.BackupFolder)]
    [InlineData("startup-settings", DesktopTarget.WindowsStartupSettings)]
    public async Task Open_passes_one_of_the_fixed_targets_to_the_program(string name, DesktopTarget target)
    {
        using var client = app.Client(await app.AdminTokenAsync());
        var response = await client.PostAsJsonAsync("/api/desktop/open", new { target = name }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains(target, app.Host.Opened);
    }

    [Theory]
    [InlineData("""{"target":"C:\\Windows"}""")]
    [InlineData("""{"target":"DATA"}""")]
    [InlineData("""{"target":null}""")]
    [InlineData("{}")]
    public async Task Open_refuses_anything_else(string json)
    {
        using var client = app.Client(await app.AdminTokenAsync());
        var before = app.Host.Opened.Count;
        var response = await client.PostAsync("/api/desktop/open", new StringContent(json, System.Text.Encoding.UTF8, "application/json"), Ct);
        var body = await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.True(body.GetProperty("fields").TryGetProperty("target", out _));
        Assert.Equal(before, app.Host.Opened.Count);
    }

    [Fact]
    public async Task A_failure_of_the_program_is_reported_with_its_own_code()
    {
        using var client = app.Client(await app.AdminTokenAsync());
        app.Host.Fail = true;
        try
        {
            var open = await client.PostAsJsonAsync("/api/desktop/open", new { target = "logs" }, Ct);
            await open.ShouldBeErrorAsync(HttpStatusCode.InternalServerError, ErrorCodes.DesktopActionFailed);
            var autostart = await client.PutAsJsonAsync("/api/desktop/autostart", new { enabled = true }, Ct);
            await autostart.ShouldBeErrorAsync(HttpStatusCode.InternalServerError, ErrorCodes.DesktopActionFailed);
        }
        finally
        {
            app.Host.Fail = false;
        }
    }

    [Fact]
    public async Task The_program_endpoints_need_the_CSRF_header_for_changes()
    {
        using var client = app.Client(await app.AdminTokenAsync(), csrf: false);
        var response = await client.PostAsJsonAsync("/api/desktop/open", new { target = "data" }, Ct);
        await response.ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.CsrfHeaderMissing);
    }

    [Theory]
    [InlineData("POST", "/api/updates/install")]
    [InlineData("GET", "/api/updates/run")]
    [InlineData("GET", "/api/updates/run/20261203-000000-abcd/log")]
    [InlineData("GET", "/api/system/connection")]
    public async Task Server_only_endpoints_do_not_exist_in_the_program(string method, string path)
    {
        using var client = app.Client(await app.AdminTokenAsync());
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method == "POST") request.Content = JsonContent.Create(new { targetVersion = "v2026.12.20" });
        var response = await client.SendAsync(request, Ct);
        var body = await response.ShouldBeErrorAsync(HttpStatusCode.NotFound, ErrorCodes.DesktopNotAvailable);
        Assert.Equal("Im Windows-Programm nicht verfügbar.", body.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Server_only_endpoints_are_gone_without_sign_in_too()
    {
        using var client = app.Client();
        var response = await client.GetAsync("/api/updates/run", Ct);
        await response.ShouldBeErrorAsync(HttpStatusCode.NotFound, ErrorCodes.DesktopNotAvailable);
    }

    [Fact]
    public async Task The_update_check_endpoints_stay()
    {
        using var client = app.Client(await app.AdminTokenAsync());
        var response = await client.GetAsync("/api/updates", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/auth/login/passkey/begin")]
    [InlineData("/api/auth/login/webauthn/begin")]
    [InlineData("/api/profile/webauthn/register/begin")]
    public async Task Passkey_sign_in_and_enrolment_are_hidden_in_the_program(string path)
    {
        using var client = app.Client(await app.AdminTokenAsync());
        var response = await client.PostAsJsonAsync(path, new { twoFactorToken = "x", discoverable = true }, Ct);
        await response.ShouldBeErrorAsync(HttpStatusCode.NotFound, ErrorCodes.DesktopNotAvailable);
    }

    [Fact]
    public async Task Database_backups_stay_available_to_the_administrator()
    {
        using var client = app.Client(await app.AdminTokenAsync());
        var response = await client.GetAsync("/api/system/backups", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}

// The server edition is unchanged: no program endpoints, no edition switch from outside.
public sealed class ServerEditionTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_server_names_its_edition_and_offers_passkeys()
    {
        using var client = app.Client();
        var body = await (await client.GetAsync("/api/version", Ct)).JsonAsync();
        Assert.Equal("server", body.GetProperty("edition").GetString());
        Assert.True(body.GetProperty("passkeys").GetBoolean());
    }

    [Fact]
    public async Task The_server_asks_for_the_setup_code()
    {
        using var client = app.Client();
        var body = await (await client.GetAsync("/api/auth/setup-required", Ct)).JsonAsync();
        Assert.True(body.GetProperty("codeRequired").GetBoolean());
    }

    [Fact]
    public async Task A_setup_without_a_code_is_refused_on_the_server()
    {
        using var client = app.Client();
        var response = await client.PostAsJsonAsync("/api/auth/setup",
            new { username = "ohne-code", password = TestSecrets.Password(), displayName = "Ohne Code" }, Ct);
        var body = await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.True(body.GetProperty("fields").TryGetProperty("setupCode", out _));
    }

    [Theory]
    [InlineData("GET", "/api/desktop")]
    [InlineData("PUT", "/api/desktop/autostart")]
    [InlineData("POST", "/api/desktop/open")]
    public async Task The_program_endpoints_do_not_exist_on_the_server(string method, string path)
    {
        // Anonymous on purpose: the endpoint is missing before any sign-in check.
        using var client = app.Client();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method != "GET") request.Content = JsonContent.Create(new { enabled = true, target = "data" });
        var response = await client.SendAsync(request, Ct);
        await response.ShouldBeErrorAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task The_window_cookie_means_nothing_on_the_server()
    {
        // The server keeps its Host allowlist; a desktop cookie neither opens nor closes anything.
        using var client = app.Client();
        client.DefaultRequestHeaders.Add("Cookie", $"{DesktopGuard.CookieName}={TestSecrets.Hex(32)}");
        var response = await client.GetAsync("/api/version", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
