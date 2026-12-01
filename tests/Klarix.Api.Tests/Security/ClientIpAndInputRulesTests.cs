using System.Net;
using Klarix.Api.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Security;

// Rate-limit partition key (IPv6 collapsed to /64), the audit address, the session-enforcement
// middleware (forced password change / forced 2FA) and the input rules shared with the frontend.
public class ClientIpAndInputRulesTests
{
    private static DefaultHttpContext WithIp(string? ip) =>
        new() { Connection = { RemoteIpAddress = ip is null ? null : IPAddress.Parse(ip) } };

    // ---------- ClientIp ----------

    [Theory]
    [InlineData("203.0.113.9", "203.0.113.9")]
    [InlineData("::ffff:203.0.113.9", "203.0.113.9")]       // IPv4-mapped IPv6 counts as the IPv4 address
    [InlineData("127.0.0.1", "127.0.0.1")]
    public void IPv4_addresses_are_keyed_individually(string ip, string expected)
    {
        Assert.Equal(expected, ClientIp.PartitionKey(WithIp(ip)));
        Assert.Equal(expected, ClientIp.Address(WithIp(ip)));
    }

    [Fact]
    public void IPv6_addresses_of_one_slash_64_share_one_bucket()
    {
        var a = ClientIp.PartitionKey(WithIp("2001:db8:1:2:aaaa:bbbb:cccc:dddd"));
        var b = ClientIp.PartitionKey(WithIp("2001:db8:1:2:1:2:3:4"));
        var c = ClientIp.PartitionKey(WithIp("2001:db8:1:2::"));

        Assert.Equal("2001:db8:1:2::/64", a);
        Assert.Equal(a, b);
        Assert.Equal(a, c);
    }

    [Fact]
    public void IPv6_addresses_of_different_slash_64_ranges_get_different_buckets()
    {
        var a = ClientIp.PartitionKey(WithIp("2001:db8:1:2::1"));
        var b = ClientIp.PartitionKey(WithIp("2001:db8:1:3::1"));
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void The_audit_address_stays_the_full_IPv6_address()
    {
        Assert.Equal("2001:db8:1:2:aaaa:bbbb:cccc:dddd", ClientIp.Address(WithIp("2001:db8:1:2:aaaa:bbbb:cccc:dddd")));
    }

    [Fact]
    public void An_unknown_remote_address_gets_the_shared_key_unknown()
    {
        Assert.Equal("unknown", ClientIp.PartitionKey(WithIp(null)));
        Assert.Equal("unknown", ClientIp.Address(WithIp(null)));
    }

    // ---------- SessionEnforcement ----------

    private static Task<TestApp> StartEnforcementAsync(UserSecurityInfo? info) =>
        TestApp.StartAsync(app =>
        {
            // Stands in for JwtBearer OnTokenValidated, which stores the database state for the request.
            app.Use((ctx, next) =>
            {
                if (info is not null) ctx.Items[SessionEnforcement.InfoItemKey] = info;
                return next();
            });
            app.UseSessionEnforcement();
            app.Map("/{**path}", () => Results.Ok("reached"));
        });

    private static async Task<(int Status, string? Code)> Call(TestApp app, string method, string path)
    {
        var response = await app.SendAsync(new HttpRequestMessage(new HttpMethod(method), "http://localhost" + path));
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        string? code = null;
        if (!response.IsSuccessStatusCode) code = System.Text.Json.JsonDocument.Parse(text).RootElement.GetProperty("code").GetString();
        return ((int)response.StatusCode, code);
    }

    [Theory]
    [InlineData("GET", "/api/transactions")]
    [InlineData("POST", "/api/accounts")]
    [InlineData("PUT", "/api/profile")]                 // only GET /api/profile is reachable
    [InlineData("GET", "/api/users")]
    public async Task While_a_password_change_is_forced_other_API_calls_are_refused(string method, string path)
    {
        await using var app = await StartEnforcementAsync(new UserSecurityInfo(1, "Benutzer", 0, MustChangePassword: true, MustSetup2FA: false));
        Assert.Equal((403, "auth.password_change_required"), await Call(app, method, path));
    }

    [Theory]
    [InlineData("GET", "/api/auth/me")]
    [InlineData("POST", "/api/auth/logout")]
    [InlineData("GET", "/api/profile")]
    [InlineData("PUT", "/api/profile/password")]
    [InlineData("POST", "/api/profile/2fa/setup")]
    [InlineData("GET", "/api/app-settings/public")]
    [InlineData("GET", "/api/version")]
    [InlineData("GET", "/api/health")]
    [InlineData("GET", "/index.html")]                  // not an API path
    public async Task While_a_password_change_is_forced_the_resolving_endpoints_stay_reachable(string method, string path)
    {
        await using var app = await StartEnforcementAsync(new UserSecurityInfo(1, "Benutzer", 0, MustChangePassword: true, MustSetup2FA: false));
        Assert.Equal((200, (string?)null), await Call(app, method, path));
    }

    [Fact]
    public async Task While_two_factor_setup_is_forced_other_API_calls_are_refused_with_their_own_code()
    {
        await using var app = await StartEnforcementAsync(new UserSecurityInfo(1, "Benutzer", 0, MustChangePassword: false, MustSetup2FA: true));
        Assert.Equal((403, "auth.two_factor_setup_required"), await Call(app, "GET", "/api/transactions"));
        Assert.Equal((200, (string?)null), await Call(app, "POST", "/api/profile/2fa/confirm"));
    }

    [Fact]
    public async Task The_password_flag_wins_when_both_flags_are_set()
    {
        await using var app = await StartEnforcementAsync(new UserSecurityInfo(1, "Benutzer", 0, MustChangePassword: true, MustSetup2FA: true));
        Assert.Equal((403, "auth.password_change_required"), await Call(app, "GET", "/api/transactions"));
    }

    [Fact]
    public async Task Without_a_flag_or_without_a_signed_in_user_nothing_is_blocked()
    {
        await using var clean = await StartEnforcementAsync(new UserSecurityInfo(1, "Benutzer", 0, false, false));
        Assert.Equal((200, (string?)null), await Call(clean, "GET", "/api/transactions"));

        await using var anonymous = await StartEnforcementAsync(null);
        Assert.Equal((200, (string?)null), await Call(anonymous, "GET", "/api/transactions"));
    }

    // ---------- FieldRules ----------

    [Theory]
    [InlineData("alice")]
    [InlineData("Alice.B-2_x@home")]
    [InlineData("Jürgen")]
    [InlineData("日本語")]
    [InlineData("  padded  ")]
    public void Valid_user_names_pass(string name)
    {
        Assert.Null(FieldRules.ValidateUsername(name));
    }

    [Theory]
    [InlineData(null, "leer")]
    [InlineData("", "leer")]
    [InlineData("   ", "leer")]
    [InlineData("has space", "nur Buchstaben")]
    [InlineData("semi;colon", "nur Buchstaben")]
    [InlineData("new\nline", "nur Buchstaben")]
    [InlineData("<script>", "nur Buchstaben")]
    [InlineData("a/b", "nur Buchstaben")]
    public void Invalid_user_names_get_a_German_message(string? name, string expectedPart)
    {
        var message = FieldRules.ValidateUsername(name)?.ToString();
        Assert.NotNull(message);
        Assert.Contains(expectedPart, message);
    }

    [Fact]
    public void A_user_name_of_64_characters_passes_65_does_not()
    {
        Assert.Null(FieldRules.ValidateUsername(new string('a', FieldRules.UsernameMaxLength)));
        var message = FieldRules.ValidateUsername(new string('a', FieldRules.UsernameMaxLength + 1))?.ToString();
        Assert.Contains("64", message);
    }

    [Fact]
    public void A_trailing_newline_does_not_sneak_past_the_anchored_pattern()
    {
        // "$" would accept "name\n"; the pattern is anchored with \z.
        var regex = new System.Text.RegularExpressions.Regex(FieldRules.UsernamePatternServer);
        Assert.Matches(regex, "name");
        Assert.DoesNotMatch(regex, "name\n");
    }

    [Fact]
    public void User_names_are_normalized_trimmed_and_upper_case_for_unique_lookups()
    {
        Assert.Equal("ALICE", FieldRules.NormalizeUsername("  Alice "));
    }
}
