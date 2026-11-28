using System.Net;
using System.Net.Http.Json;
using System.Text;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Integration;

// The real Program.cs pipeline (host allowlist, CSRF header, security headers, unified error shape)
// against a throwaway PostgreSQL database. Anonymous endpoint used throughout: GET /api/app-settings/public.
public class PipelineTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Health_answers_ok_for_any_host_name()
    {
        PgTest.Require();
        using var client = app.Client();
        var response = await client.GetAsync("http://some-internal-name/api/health", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("{\"status\":\"ok\"}", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task An_unknown_host_name_is_refused_with_host_not_allowed()
    {
        PgTest.Require();
        using var client = app.Client();
        var response = await client.GetAsync("http://evil.example/api/app-settings/public", Ct);

        var body = await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "host_not_allowed");
        Assert.Contains("ALLOWED_HOSTS", body.GetProperty("message").GetString());
    }

    [Theory]
    [InlineData("http://localhost/api/app-settings/public")]
    [InlineData("http://127.0.0.1/api/app-settings/public")]
    [InlineData("http://192.0.2.20/api/app-settings/public")]
    public async Task Localhost_and_ip_addresses_work_without_any_configuration(string url)
    {
        PgTest.Require();
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(url, Ct)).StatusCode);
    }

    [Theory]
    [InlineData("POST", "/api/auth/login")]
    [InlineData("PUT", "/api/app-settings")]
    [InlineData("DELETE", "/api/accounts/1")]
    [InlineData("PATCH", "/api/accounts/1/balance")]
    public async Task A_state_changing_request_without_the_csrf_header_is_refused_before_anything_else_happens(string method, string path)
    {
        PgTest.Require();
        using var client = app.Client(csrf: false);
        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path), Ct);

        await response.ShouldBeErrorAsync(HttpStatusCode.Forbidden, "csrf_header_missing");
    }

    [Fact]
    public async Task The_csrf_header_alone_is_not_authentication()
    {
        PgTest.Require();
        using var client = app.Client();
        var response = await client.PostAsJsonAsync("/api/accounts", new { name = "x" }, Ct);
        await response.ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task API_responses_carry_the_hardening_headers_and_hide_the_server()
    {
        PgTest.Require();
        using var client = app.Client();
        var response = await client.GetAsync("/api/app-settings/public", Ct);

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("default-src 'none'; frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.False(response.Headers.Contains("Server"));
        Assert.False(response.Headers.Contains("X-Powered-By"));
    }

    [Fact]
    public async Task A_protected_endpoint_without_a_token_answers_401_in_the_unified_shape()
    {
        PgTest.Require();
        using var client = app.Client();
        var response = await client.GetAsync("/api/accounts", Ct);

        await response.ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
        Assert.Contains("Bearer", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task A_garbage_or_foreign_signed_token_is_treated_as_not_signed_in()
    {
        PgTest.Require();
        // A well-formed JWT signed with some other key (HS256, valid issuer/audience): must be rejected.
        var forged = TestSecrets.ForgedAdminJwt("klarix-api", "klarix-ui");
        foreach (var token in new[] { "garbage", forged })
        {
            using var client = app.Client(bearer: token);
            var response = await client.GetAsync("/api/accounts", Ct);
            await response.ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
        }
    }

    [Fact]
    public async Task An_unknown_API_route_answers_a_JSON_404_never_the_page()
    {
        PgTest.Require();
        using var client = app.Client();
        var response = await client.GetAsync("/api/does-not-exist", Ct);

        await response.ShouldBeErrorAsync(HttpStatusCode.NotFound, "not_found");
        Assert.StartsWith("application/json", response.Content.Headers.ContentType?.ToString());
    }

    [Fact]
    public async Task A_method_without_an_endpoint_answers_the_unified_JSON_404()
    {
        PgTest.Require();
        // The catch-all /api/{**rest} fallback matches every method, so routing never produces a 405 for /api/*.
        using var client = app.Client();
        var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/health"), Ct);
        await response.ShouldBeErrorAsync(HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_non_JSON_body_answers_415_in_the_unified_shape()
    {
        PgTest.Require();
        using var client = app.Client();
        var response = await client.PostAsync("/api/auth/login", new StringContent("username=a", Encoding.UTF8, "text/plain"), Ct);
        await response.ShouldBeErrorAsync(HttpStatusCode.UnsupportedMediaType, "unsupported_media_type");
    }

    [Theory]
    [InlineData("application/xml")]
    [InlineData("application/x-www-form-urlencoded")]
    [InlineData("text/html")]
    public async Task Other_content_types_are_answered_in_the_unified_shape_without_the_English_ProblemDetails(string contentType)
    {
        PgTest.Require();
        using var client = app.Client();
        var response = await client.PostAsync("/api/auth/login", new StringContent("username=a", Encoding.UTF8, contentType), Ct);

        var body = await response.ShouldBeErrorAsync(HttpStatusCode.UnsupportedMediaType, "unsupported_media_type");
        Assert.Equal("Erwartet wird JSON (Content-Type: application/json).", body.GetProperty("message").GetString());
        Assert.False(body.TryGetProperty("traceId", out _), "no ProblemDetails fields");
        Assert.False(body.TryGetProperty("title", out _), "no ProblemDetails fields");
        Assert.StartsWith("application/json", response.Content.Headers.ContentType?.ToString());
    }

    [Fact]
    public async Task Broken_JSON_answers_400_validation_failed_without_parser_internals()
    {
        PgTest.Require();
        using var client = app.Client();
        var response = await client.PostAsync("/api/auth/login", new StringContent("{not json", Encoding.UTF8, "application/json"), Ct);

        var body = await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed");
        var raw = body.GetRawText();
        Assert.DoesNotContain("System.Text.Json", raw);
        Assert.DoesNotContain("LineNumber", raw);
        Assert.Equal("Die Anfrage enthält kein gültiges JSON.", body.GetProperty("fields").GetProperty("").GetString());
    }

    [Fact]
    public async Task An_overlong_field_is_reported_per_field_in_German()
    {
        PgTest.Require();
        using var client = app.Client();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username = new string('a', 300), password = "x" }, Ct);

        var body = await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed");
        Assert.Contains("256", body.GetProperty("fields").GetProperty("username").GetString());
    }

    [Fact]
    public async Task Public_settings_expose_nothing_secret_to_anonymous_callers()
    {
        PgTest.Require();
        using var client = app.Client();
        var raw = await client.GetStringAsync("/api/app-settings/public", Ct);

        foreach (var forbidden in new[] { "password", "secret", "encryption", "token", "connection" })
            Assert.DoesNotContain(forbidden, raw, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_setup_status_names_the_code_file_but_not_its_server_path()
    {
        PgTest.Require();
        using var client = app.Client();
        var raw = await client.GetStringAsync("/api/auth/setup-required", Ct);

        Assert.Contains("\"required\":true", raw);
        Assert.Contains("setup-code.txt", raw);
        Assert.DoesNotContain(app.DataPath, raw);
        Assert.DoesNotContain("klarix-tests-", raw);
    }
}
