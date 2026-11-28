using System.Net;
using System.Text.Json;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Klarix.Api.Tests.Security;

// Host allowlist (DNS rebinding), CSRF header for state-changing API calls, security response headers.
// The real RequestHardening middleware runs in an in-memory host, the endpoints behind it are stubs.
public class RequestHardeningTests
{
    private static HostAllowlist Allowlist(string? allowedHosts = null, ILogger<HostAllowlist>? logger = null) =>
        new(TestConfig.Of(("ALLOWED_HOSTS", allowedHosts)), logger ?? NullLogger<HostAllowlist>.Instance);

    private static Task<TestApp> StartAsync(string? allowedHosts = null) =>
        TestApp.StartAsync(app =>
        {
            app.UseRequestHardening(Allowlist(allowedHosts));
            app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
            app.MapMethods("/api/things", ["GET", "HEAD", "OPTIONS", "POST", "PUT", "PATCH", "DELETE"], () => Results.Ok(new { done = true }));
            app.MapPost("/not-api", () => Results.Ok("page post"));
            app.MapGet("/index", () => Results.Text("<html></html>", "text/html"));
        });

    private static HttpRequestMessage Request(HttpMethod method, string url, string? csrf = null)
    {
        var msg = new HttpRequestMessage(method, url);
        if (csrf is not null) msg.Headers.TryAddWithoutValidation(RequestHardening.CsrfHeaderName, csrf);
        return msg;
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return doc.RootElement.Clone();
    }

    // ---------- host allowlist (middleware) ----------

    [Fact]
    public async Task An_unknown_host_is_refused_with_400_host_not_allowed_and_the_unified_error_shape()
    {
        await using var app = await StartAsync();
        var response = await app.SendAsync(Request(HttpMethod.Get, "http://evil.example/api/things"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await JsonOf(response);
        Assert.Equal("host_not_allowed", body.GetProperty("code").GetString());
        Assert.Contains("evil.example", body.GetProperty("message").GetString());
        Assert.Contains("ALLOWED_HOSTS", body.GetProperty("message").GetString());
        Assert.Matches("^[0-9A-F]{10}$", body.GetProperty("errorId").GetString()!);
    }

    [Fact]
    public async Task A_refused_request_still_carries_the_security_headers()
    {
        await using var app = await StartAsync();
        var response = await app.SendAsync(Request(HttpMethod.Get, "http://evil.example/api/things"));

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Theory]
    [InlineData("http://localhost/api/things")]
    [InlineData("http://LOCALHOST/api/things")]
    [InlineData("http://app.localhost/api/things")]
    [InlineData("http://127.0.0.1/api/things")]
    [InlineData("http://192.0.2.20:5173/api/things")]
    [InlineData("http://[::1]/api/things")]
    public async Task Localhost_and_ip_literals_are_always_accepted_even_without_ALLOWED_HOSTS(string url)
    {
        await using var app = await StartAsync();
        var response = await app.SendAsync(Request(HttpMethod.Get, url));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_health_probe_is_exempt_from_the_host_check()
    {
        await using var app = await StartAsync();
        var response = await app.SendAsync(Request(HttpMethod.Get, "http://some-internal-name/api/health"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Only_the_health_path_is_exempt_not_its_neighbours()
    {
        await using var app = await StartAsync();
        var response = await app.SendAsync(Request(HttpMethod.Get, "http://some-internal-name/api/health/extra"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_listed_host_and_its_wildcard_subdomains_pass()
    {
        await using var app = await StartAsync("klarix.example.org, *.home.example.net");
        foreach (var host in new[] { "klarix.example.org", "KLARIX.Example.ORG", "a.home.example.net", "a.b.home.example.net" })
        {
            var response = await app.SendAsync(Request(HttpMethod.Get, $"http://{host}/api/things"));
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{host} should be accepted but got {(int)response.StatusCode}");
        }
        var rejected = await app.SendAsync(Request(HttpMethod.Get, "http://other.example.org/api/things"));
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
    }

    // ---------- CSRF header ----------

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task A_state_changing_API_request_without_the_header_is_refused_with_403(string method)
    {
        await using var app = await StartAsync();
        var response = await app.SendAsync(Request(new HttpMethod(method), "http://localhost/api/things"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await JsonOf(response);
        Assert.Equal("csrf_header_missing", body.GetProperty("code").GetString());
        Assert.Contains("X-Klarix-Request", body.GetProperty("message").GetString());
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task A_state_changing_API_request_with_the_header_passes(string method)
    {
        await using var app = await StartAsync();
        var response = await app.SendAsync(Request(new HttpMethod(method), "http://localhost/api/things", csrf: "1"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("true")]
    [InlineData("")]
    [InlineData("11")]
    public async Task Only_the_exact_header_value_1_counts(string value)
    {
        await using var app = await StartAsync();
        var response = await app.SendAsync(Request(HttpMethod.Post, "http://localhost/api/things", csrf: value));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    [InlineData("OPTIONS")]
    public async Task Safe_methods_need_no_header(string method)
    {
        await using var app = await StartAsync();
        var response = await app.SendAsync(Request(new HttpMethod(method), "http://localhost/api/things"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Requests_outside_the_API_need_no_header()
    {
        await using var app = await StartAsync();
        var response = await app.SendAsync(Request(HttpMethod.Post, "http://localhost/not-api"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_host_check_runs_before_the_csrf_check()
    {
        await using var app = await StartAsync();
        var response = await app.SendAsync(Request(HttpMethod.Post, "http://evil.example/api/things"));
        Assert.Equal("host_not_allowed", (await JsonOf(response)).GetProperty("code").GetString());
    }

    // ---------- response headers ----------

    [Fact]
    public async Task API_responses_get_a_strict_CSP_and_are_not_cacheable()
    {
        await using var app = await StartAsync();
        var response = await app.GetAsync("http://localhost/api/things");

        Assert.Equal("default-src 'none'; frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.False(response.Headers.Contains("Server"));
        Assert.False(response.Headers.Contains("X-Powered-By"));
    }

    [Fact]
    public async Task Pages_get_a_self_only_CSP_without_external_hosts_and_without_scripts_from_elsewhere()
    {
        await using var app = await StartAsync();
        var response = await app.GetAsync("http://localhost/index");
        var csp = response.Headers.GetValues("Content-Security-Policy").Single();

        Assert.Contains("default-src 'self'", csp);
        Assert.Contains("script-src 'self'", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Contains("object-src 'none'", csp);
        Assert.DoesNotContain("http:", csp);
        Assert.DoesNotContain("https:", csp);
        Assert.DoesNotContain("unsafe-eval", csp);
        Assert.False(response.Headers.CacheControl?.NoStore ?? false);   // static pages stay cacheable
    }

    [Fact]
    public async Task Passkeys_stay_permitted_for_the_own_origin_in_the_permissions_policy()
    {
        await using var app = await StartAsync();
        var response = await app.GetAsync("http://localhost/api/things");
        var policy = response.Headers.GetValues("Permissions-Policy").Single();
        Assert.Contains("publickey-credentials-get=(self)", policy);
        Assert.Contains("publickey-credentials-create=(self)", policy);
        Assert.Contains("camera=()", policy);
    }

    // ---------- HostAllowlist unit behaviour ----------

    [Theory]
    [InlineData("klarix.example.org", "klarix.example.org", true)]
    [InlineData("klarix.example.org", "Klarix.Example.Org.", true)]            // case and trailing dot
    [InlineData("klarix.example.org", "evil.example.org", false)]
    [InlineData("klarix.example.org", "klarix.example.org.evil.com", false)]
    [InlineData("*.example.org", "a.example.org", true)]
    [InlineData("*.example.org", "example.org", false)]                       // the bare domain must be listed explicitly
    [InlineData("*.example.org", "evilexample.org", false)]                   // suffix match needs the dot
    [InlineData("*.example.org", "a.example.org.evil.com", false)]
    [InlineData("a.example.org;b.example.org", "b.example.org", true)]        // ; separated
    [InlineData("a.example.org b.example.org", "b.example.org", true)]        // space separated
    [InlineData("", "anything.example.org", false)]
    [InlineData("", "localhost", true)]
    [InlineData("", "127.0.0.1", true)]
    [InlineData("", "[::1]", true)]
    [InlineData("", "2001:db8::1", true)]
    [InlineData("", "127.0.0.1.evil.com", false)]                              // looks like an IP, is a name
    [InlineData("", "", false)]
    public void IsAllowed_matches_the_documented_rules(string allowed, string host, bool expected)
    {
        Assert.Equal(expected, Allowlist(allowed).IsAllowed(host));
    }

    [Fact]
    public void A_star_entry_is_ignored_with_a_warning_instead_of_switching_the_check_off()
    {
        var logger = new CapturingLogger<HostAllowlist>();
        var allowlist = Allowlist("*", logger);

        Assert.False(allowlist.IsAllowed("evil.example"));
        Assert.Empty(allowlist.Configured);
        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("\"*\""));
    }

    [Fact]
    public void The_legacy_AllowedHostnames_key_is_used_when_ALLOWED_HOSTS_is_absent()
    {
        var allowlist = new HostAllowlist(TestConfig.Of(("AllowedHostnames", "old.example.org")), NullLogger<HostAllowlist>.Instance);
        Assert.True(allowlist.IsAllowed("old.example.org"));
    }

    [Fact]
    public async Task A_very_long_host_name_is_truncated_in_the_message()
    {
        await using var app = await StartAsync();
        var longHost = new string('a', 200) + ".example";
        var request = Request(HttpMethod.Get, "http://localhost/api/things");
        request.Headers.Host = longHost;
        var response = await app.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var message = (await JsonOf(response)).GetProperty("message").GetString()!;
        Assert.DoesNotContain(longHost, message);
        Assert.Contains("…", message);
    }
}
