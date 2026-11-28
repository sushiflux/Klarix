using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Text;
using Klarix.Api.Tests.Support;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Klarix.Api.Tests.Integration;

// The product was renamed. Everything an installed system still carries has to keep working for the
// transition, and the identifiers that must never change have to stay. The old names are spelled out as literals on
// purpose: they are the contract with installations in the field, so a test must not read them from the code it checks.
public class RenameTransitionTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int _names;
    private static string NewName(string prefix) => $"{prefix}rn{Interlocked.Increment(ref _names)}";

    private async Task<ApiHelpers.SignedIn> NewUserAsync(string prefix)
    {
        var admin = await app.AdminTokenAsync();
        var name = NewName(prefix);
        await ApiHelpers.CreateUserAsync(app, admin, name);
        return await ApiHelpers.LoginAsync(app, name);
    }

    // The raw refresh token of a sign-in (what a browser of the old version holds under the old cookie name).
    private static string RawRefreshToken(HttpResponseMessage response)
    {
        var cookie = ApiHelpers.CookieValue(response, "klarix_refresh")!.Split(';')[0];
        return cookie["klarix_refresh=".Length..];
    }

    private static HttpRequestMessage Post(string url, string cookieHeader)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("Cookie", cookieHeader);
        return request;
    }

    private static List<string> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values.ToList() : [];

    private static bool Expires(string setCookie) =>
        setCookie.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase);

    // ---------- refresh cookie: old name read, new name set, old name expired ----------

    [Fact]
    public async Task A_refresh_with_only_the_old_cookie_name_succeeds_and_hands_out_the_new_cookie_and_expires_the_old_one()
    {
        PgTest.Require();
        var user = await NewUserAsync("legacyrefresh");
        var raw = RawRefreshToken(user.Response);

        using var client = app.Client();
        var response = await client.SendAsync(Post("/api/auth/refresh", LegacyNames.LegacyRefreshCookieName + "=" + raw), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookies = SetCookies(response);
        var fresh = Assert.Single(cookies, c => c.StartsWith("klarix_refresh=", StringComparison.Ordinal));
        var newRaw = fresh["klarix_refresh=".Length..].Split(';')[0];
        Assert.NotEmpty(newRaw);
        Assert.NotEqual(raw, newRaw);   // rotated, not echoed
        Assert.False(Expires(fresh), fresh);
        // The old name is expired on the same path, in both variants: the old cookie was written with Secure, and a Secure
        // cookie is only replaced by a Secure Set-Cookie; the variant without the flag covers a cookie stored without it.
        var expired = cookies.Where(c => c.StartsWith(LegacyNames.LegacyRefreshCookieName + "=", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(expired);
        Assert.All(expired, c =>
        {
            Assert.True(Expires(c), c);
            Assert.Contains("path=/api/auth", c, StringComparison.OrdinalIgnoreCase);
        });
        Assert.Contains(expired, c => c.Contains("secure", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(expired, c => !c.Contains("secure", StringComparison.OrdinalIgnoreCase));

        // The session carries on under the new name only.
        using var next = app.Client();
        var again = await next.SendAsync(Post("/api/auth/refresh", "klarix_refresh=" + newRaw), Ct);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.DoesNotContain(SetCookies(again), c => c.StartsWith(LegacyNames.LegacyRefreshCookieName + "=", StringComparison.Ordinal));   // nothing left to expire
    }

    [Fact]
    public async Task Replaying_an_old_refresh_token_under_the_old_cookie_name_is_refused_as_reuse()
    {
        PgTest.Require();
        var user = await NewUserAsync("legacyreplay");
        var raw = RawRefreshToken(user.Response);
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(Post("/api/auth/refresh", LegacyNames.LegacyRefreshCookieName + "=" + raw), Ct)).StatusCode);

        // Past the short window in which a second tab may legitimately present the just-rotated token.
        await app.ExecuteSqlAsync($"UPDATE \"RefreshTokens\" SET \"RevokedAt\" = now() - interval '10 minutes' WHERE \"UserId\" = {user.UserId} AND \"ReplacedByTokenHash\" IS NOT NULL");
        var replay = await client.SendAsync(Post("/api/auth/refresh", LegacyNames.LegacyRefreshCookieName + "=" + raw), Ct);

        await replay.ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.refresh_reused");
    }

    [Fact]
    public async Task Logout_with_only_the_old_cookie_name_ends_the_session_and_clears_both_names()
    {
        PgTest.Require();
        var user = await NewUserAsync("legacylogout");
        var raw = RawRefreshToken(user.Response);

        using var anonymous = app.Client();
        var logout = await anonymous.SendAsync(Post("/api/auth/logout", LegacyNames.LegacyRefreshCookieName + "=" + raw), Ct);

        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);
        var cookies = SetCookies(logout);
        Assert.Contains(cookies, c => c.StartsWith("klarix_refresh=;", StringComparison.Ordinal) && Expires(c));
        Assert.Contains(cookies, c => c.StartsWith(LegacyNames.LegacyRefreshCookieName + "=;", StringComparison.Ordinal) && Expires(c));

        // The token behind the old cookie is really revoked, not just forgotten by the browser.
        var refresh = await anonymous.SendAsync(Post("/api/auth/refresh", LegacyNames.LegacyRefreshCookieName + "=" + raw), Ct);
        await refresh.ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.refresh_invalid");
    }

    [Fact]
    public async Task When_both_cookie_names_arrive_the_new_one_decides()
    {
        PgTest.Require();
        var user = await NewUserAsync("bothcookies");
        var raw = RawRefreshToken(user.Response);

        using var client = app.Client();
        var response = await client.SendAsync(Post("/api/auth/refresh", $"klarix_refresh={raw}; {LegacyNames.LegacyRefreshCookieName}=not-a-valid-token"), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(SetCookies(response), c => c.StartsWith(LegacyNames.LegacyRefreshCookieName + "=", StringComparison.Ordinal) && Expires(c));
    }

    // ---------- fixed identifiers ----------

    [Fact]
    public void The_data_protection_application_name_stays_the_original_one()
    {
        PgTest.Require();
        // Part of the key derivation of data protection: a changed name would make everything protected under the old
        // one unreadable. Not a product label, so it does not follow the rename.
        var options = app.Services.GetRequiredService<IOptions<DataProtectionOptions>>().Value;
        Assert.Equal(LegacyNames.LegacyDataProtectionApplicationName, options.ApplicationDiscriminator);
    }
}

// The same app with a signing key the test knows, so it can mint access tokens with a chosen issuer and audience.
public sealed class KnownKeyApp() : KlarixApp(new() { ["Jwt:Secret"] = KnownKeyApp.Secret })
{
    public static readonly string Secret = TestConfig.RandomSecret();
}

public class LegacyIssuerTests(KnownKeyApp app) : IClassFixture<KnownKeyApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // A token with the claims of a real sign-in, re-signed with the known key for the given issuer and audience.
    private async Task<string> TokenFor(string issuer, string audience)
    {
        var real = new JwtSecurityTokenHandler().ReadJwtToken(await app.AdminTokenAsync());
        string[] skip = ["iss", "aud", "exp", "nbf", "iat"];
        var claims = real.Claims.Where(c => !skip.Contains(c.Type)).ToList();
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(KnownKeyApp.Secret));
        var token = new JwtSecurityToken(issuer, audience, claims, expires: DateTime.UtcNow.AddMinutes(10),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task<HttpResponseMessage> MeAsync(string token)
    {
        using var client = app.Client(bearer: token);
        return await client.GetAsync("/api/auth/me", Ct);
    }

    [Fact]
    public async Task The_issuer_and_audience_of_new_tokens_are_the_new_names()
    {
        PgTest.Require();
        var real = new JwtSecurityTokenHandler().ReadJwtToken(await app.AdminTokenAsync());
        Assert.Equal("klarix-api", real.Issuer);
        Assert.Contains("klarix-ui", real.Audiences);
    }

    [Theory]
    [InlineData("klarix-api", "klarix-ui")]   // today's names: proves the helper signs a token the server accepts
    [InlineData(LegacyNames.LegacyIssuer, LegacyNames.LegacyAudience)]     // an access token issued before the rename (15 minutes) must still pass
    public async Task A_correctly_signed_token_with_the_old_or_the_new_issuer_and_audience_is_accepted(string issuer, string audience)
    {
        PgTest.Require();
        var response = await MeAsync(await TokenFor(issuer, audience));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("evil-api", "klarix-ui")]
    [InlineData("klarix-api", "evil-ui")]
    [InlineData("evil-api", LegacyNames.LegacyAudience)]
    [InlineData(LegacyNames.LegacyIssuer, "evil-ui")]
    public async Task A_correctly_signed_token_with_a_foreign_issuer_or_audience_is_refused(string issuer, string audience)
    {
        PgTest.Require();
        var response = await MeAsync(await TokenFor(issuer, audience));
        await response.ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task A_token_with_the_old_names_and_a_foreign_signature_is_still_refused()
    {
        PgTest.Require();
        var forged = TestSecrets.ForgedAdminJwt(LegacyNames.LegacyIssuer, LegacyNames.LegacyAudience);
        await (await MeAsync(forged)).ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }
}
