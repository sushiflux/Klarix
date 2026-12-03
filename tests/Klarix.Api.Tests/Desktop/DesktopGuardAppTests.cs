using System.Net;
using System.Net.Http.Json;
using Klarix.Api.Desktop;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;

namespace Klarix.Api.Tests.Desktop;

// The window guard of the in-process server, against the real app on a real loopback socket.
[Collection(DesktopCollection.Name)]
public sealed class DesktopGuardAppTests(DesktopGuardAppTests.App app) : IClassFixture<DesktopGuardAppTests.App>
{
    public sealed class App : DesktopApp;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, string? host = null, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (host is not null) request.Headers.Host = host;
        if (body is not null) request.Content = JsonContent.Create(body);
        return await client.SendAsync(request, Ct);
    }

    [Fact]
    public void The_server_listens_on_the_IPv4_loopback_address_only()
    {
        var addresses = app.App.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses;
        Assert.Equal([$"http://127.0.0.1:{app.Port}"], addresses);
    }

    [Fact]
    public void Data_protection_keys_are_bound_to_the_Windows_account()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("DPAPI exists on Windows only (the program's only platform).");
        var protector = app.App.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("klarix-tests");
        Assert.Equal("probe", protector.Unprotect(protector.Protect("probe")));

        var keyFile = Assert.Single(Directory.GetFiles(Path.Combine(app.DataPath, "keys"), "key-*.xml"));
        var xml = File.ReadAllText(keyFile);
        Assert.Contains("DpapiXmlDecryptor", xml);
        Assert.DoesNotContain("<masterKey", xml, StringComparison.Ordinal);   // the key material is only in the encrypted blob
    }

    [Fact]
    public async Task Health_answers_without_the_cookie()
    {
        using var client = app.Client(windowCookie: false);
        var response = await client.GetAsync("/api/health", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/version")]
    [InlineData("/api/auth/setup-required")]
    [InlineData("/api/does-not-exist")]
    [InlineData("/API/VERSION")]
    public async Task Every_other_API_request_without_the_cookie_gets_403(string path)
    {
        using var client = app.Client(windowCookie: false);
        var response = await client.GetAsync(path, Ct);
        var body = await response.ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.DesktopAccessDenied);
        Assert.Equal("Diese Anfrage kam nicht aus dem Klarix-Fenster.", body.GetProperty("message").GetString());
    }

    [Fact]
    public async Task The_sign_in_is_not_reachable_without_the_cookie_so_passwords_cannot_be_guessed()
    {
        using var client = app.Client(windowCookie: false);
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username = "jemand", password = TestSecrets.WrongPassword() }, Ct);
        await response.ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.DesktopAccessDenied);
    }

    [Theory]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000")]   // right shape, wrong value
    [InlineData("short")]
    [InlineData("")]
    public async Task A_wrong_cookie_is_refused(string cookie)
    {
        using var client = app.Client(windowCookie: false, extraCookie: $"{DesktopGuard.CookieName}={cookie}");
        var response = await client.GetAsync("/api/version", Ct);
        await response.ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.DesktopAccessDenied);
    }

    [Fact]
    public async Task The_cookie_in_upper_case_is_refused()
    {
        using var client = app.Client(windowCookie: false, extraCookie: $"{DesktopGuard.CookieName}={app.AccessToken.ToUpperInvariant()}");
        var response = await client.GetAsync("/api/version", Ct);
        await response.ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.DesktopAccessDenied);
    }

    [Fact]
    public async Task With_the_cookie_the_API_answers_and_names_the_desktop_edition()
    {
        using var client = app.Client();
        var response = await client.GetAsync("/api/version", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.JsonAsync();
        Assert.Equal("desktop", body.GetProperty("edition").GetString());
        Assert.False(body.GetProperty("passkeys").GetBoolean());
        Assert.Equal("nightly", body.GetProperty("channel").GetString());
    }

    [Theory]
    [InlineData("localhost:{port}")]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.1:1")]
    [InlineData("[::1]:{port}")]
    [InlineData("rebind.example:{port}")]
    [InlineData("127.000.000.001:{port}")]
    public async Task A_wrong_Host_is_refused_with_the_cookie_too(string hostTemplate)
    {
        var host = hostTemplate.Replace("{port}", app.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var client = app.Client();

        var page = await SendAsync(client, HttpMethod.Get, "/", host);
        await page.ShouldBeErrorAsync(HttpStatusCode.BadRequest, ErrorCodes.HostNotAllowed);

        var api = await SendAsync(client, HttpMethod.Get, "/api/version", host);
        await api.ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.DesktopAccessDenied);

        var health = await SendAsync(client, HttpMethod.Get, "/api/health", host);
        await health.ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.DesktopAccessDenied);
    }

    [Fact]
    public async Task The_page_is_served_for_the_exact_Host_without_the_cookie()
    {
        using var client = app.Client(windowCookie: false);
        var response = await client.GetAsync("/", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<title>Klarix</title>", await response.Content.ReadAsStringAsync(Ct));
        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Contains("connect-src 'self'", response.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Fact]
    public async Task The_CSRF_header_rule_still_applies_behind_the_guard()
    {
        using var client = app.Client(csrf: false);
        var response = await client.PostAsJsonAsync("/api/auth/logout", new { }, Ct);
        await response.ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.CsrfHeaderMissing);
    }

    [Fact]
    public async Task Forwarded_headers_are_ignored()
    {
        // Rate limits and the activity log must see the real (loopback) peer, not an address a local caller claims.
        using var client = app.Client();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.9");
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        var response = await client.GetAsync("/api/version", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Refused_hosts_are_logged_once_and_the_token_never()
    {
        using var client = app.Client();
        for (var i = 0; i < 3; i++)
            await SendAsync(client, HttpMethod.Get, "/api/version", "once.example:80");

        Assert.Single(app.Logs, l => l.Message.Contains("„once.example:80“", StringComparison.Ordinal));
        Assert.DoesNotContain(app.Logs, l => l.Message.Contains(app.AccessToken, StringComparison.OrdinalIgnoreCase));
    }
}
