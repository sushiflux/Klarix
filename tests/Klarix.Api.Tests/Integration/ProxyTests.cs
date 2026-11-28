using System.Net;
using System.Net.Http.Json;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Integration;

// ALLOWED_HOSTS and TRUSTED_PROXIES in the real app (ProxiedApp: ALLOWED_HOSTS "klarix.example.org,*.lan.example.net",
// TRUSTED_PROXIES "192.0.2.5, 10.9.0.0/16"). The effective client address is observed through the per-address
// rate limit of the sign-in endpoint: 10 attempts per five minutes, the 11th is answered with 429.
public class ProxyTests(ProxiedApp app) : IClassFixture<ProxiedApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static int _n;

    // ---------- ALLOWED_HOSTS ----------

    [Theory]
    [InlineData("klarix.example.org", HttpStatusCode.OK)]
    [InlineData("KLARIX.Example.Org", HttpStatusCode.OK)]
    [InlineData("nas.lan.example.net", HttpStatusCode.OK)]
    [InlineData("a.b.lan.example.net", HttpStatusCode.OK)]
    [InlineData("localhost", HttpStatusCode.OK)]
    [InlineData("lan.example.net", HttpStatusCode.BadRequest)]                  // the bare domain is not covered by *.lan.example.net
    [InlineData("evil.example", HttpStatusCode.BadRequest)]
    [InlineData("klarix.example.org.evil.com", HttpStatusCode.BadRequest)]
    [InlineData("xklarix.example.org", HttpStatusCode.BadRequest)]
    [InlineData("evillan.example.net", HttpStatusCode.BadRequest)]
    public async Task Only_listed_host_names_localhost_and_ip_addresses_are_served(string host, HttpStatusCode expected)
    {
        PgTest.Require();
        using var client = app.Client();
        var response = await client.GetAsync($"http://{host}/api/app-settings/public", Ct);

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.BadRequest)
            await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "host_not_allowed");
    }

    // ---------- TRUSTED_PROXIES ----------

    private async Task<HttpStatusCode> LoginAttemptAsync(string peer, string? forwardedFor = null, string? forwardedProto = null, string? user = null, string? password = null)
    {
        using var client = app.Client(peer);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { username = user ?? "nobody" + Interlocked.Increment(ref _n), password = password ?? TestSecrets.WrongPassword() }),
        };
        if (forwardedFor is not null) request.Headers.TryAddWithoutValidation("X-Forwarded-For", forwardedFor);
        if (forwardedProto is not null) request.Headers.TryAddWithoutValidation("X-Forwarded-Proto", forwardedProto);
        return (await client.SendAsync(request, Ct)).StatusCode;
    }

    // Sends 11 attempts; the first element tells whether the 11th was rate limited.
    private async Task<bool> EleventhIsLimitedAsync(string peer, Func<int, string?> forwardedFor)
    {
        HttpStatusCode last = default;
        for (var i = 0; i < 11; i++) last = await LoginAttemptAsync(peer, forwardedFor(i));
        return last == HttpStatusCode.TooManyRequests;
    }

    [Fact]
    public async Task A_client_that_is_not_a_trusted_proxy_cannot_choose_its_address_with_X_Forwarded_For()
    {
        PgTest.Require();
        // Different spoofed addresses every time: if they were honoured, the limit would never trigger.
        Assert.True(await EleventhIsLimitedAsync("203.0.113.9", i => $"198.51.100.{i + 1}"));
    }

    [Theory]
    [InlineData("192.0.2.5")]    // the single listed proxy address
    [InlineData("10.9.3.4")]     // inside the listed 10.9.0.0/16 range
    [InlineData("127.0.0.1")]    // loopback is always trusted
    public async Task A_trusted_proxy_gives_every_forwarded_client_its_own_limit(string proxy)
    {
        PgTest.Require();
        var run = Interlocked.Increment(ref _n);
        Assert.False(await EleventhIsLimitedAsync(proxy, i => $"198.51.{run % 200}.{i + 1}"));
    }

    [Theory]
    [InlineData("192.0.2.5")]
    [InlineData("10.9.3.4")]
    public async Task A_trusted_proxy_still_limits_one_forwarded_client_that_keeps_trying(string proxy)
    {
        PgTest.Require();
        var client = $"198.51.100.{Interlocked.Increment(ref _n) % 200 + 1}";
        Assert.True(await EleventhIsLimitedAsync(proxy, _ => client));
    }

    [Fact]
    public async Task An_address_just_outside_the_trusted_range_is_not_trusted()
    {
        PgTest.Require();
        Assert.True(await EleventhIsLimitedAsync("10.10.0.1", i => $"198.51.100.{i + 1}"));
        Assert.True(await EleventhIsLimitedAsync("192.0.2.6", i => $"198.51.100.{i + 1}"));
    }

    [Fact]
    public async Task Only_the_last_forwarded_hop_counts_a_client_cannot_prepend_a_fake_address()
    {
        PgTest.Require();
        // ForwardLimit is 1: the entry the trusted proxy appended is the client, whatever came before it.
        var real = $"198.51.100.{Interlocked.Increment(ref _n) % 200 + 1}";
        Assert.True(await EleventhIsLimitedAsync("192.0.2.5", i => $"1.1.1.{i + 1}, {real}"));
    }

    [Fact]
    public async Task IPv6_clients_of_one_slash_64_share_one_limit_other_prefixes_do_not()
    {
        PgTest.Require();
        var prefix = Interlocked.Increment(ref _n) % 1000;
        Assert.True(await EleventhIsLimitedAsync("192.0.2.5", i => $"2001:db8:{prefix}:1::{i + 1}"));               // same /64, rotating suffix
        Assert.False(await EleventhIsLimitedAsync("192.0.2.5", i => $"2001:db8:{prefix + 1000}:{i + 1}::1"));       // a new /64 each time
    }

    [Fact]
    public async Task The_forwarded_scheme_is_honoured_from_a_trusted_proxy_only_it_decides_the_Secure_flag_of_the_cookie()
    {
        PgTest.Require();
        await app.AdminTokenAsync();   // creates the first administrator (setup code from the data folder)

        async Task<string?> CookieFor(string peer, string? proto)
        {
            using var client = app.Client(peer);
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            {
                Content = JsonContent.Create(new { username = KlarixApp.AdminUser, password = KlarixApp.AdminPassword }),
            };
            if (proto is not null) request.Headers.TryAddWithoutValidation("X-Forwarded-Proto", proto);
            // A fresh forwarded client per call keeps the sign-in rate limit of the shared proxy address out of the way.
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", $"198.51.{Interlocked.Increment(ref _n) % 200}.77");
            var response = await client.SendAsync(request, Ct);
            response.EnsureSuccessStatusCode();
            return ApiHelpers.CookieValue(response, "klarix_refresh");
        }

        var viaTrustedProxy = await CookieFor("192.0.2.5", "https");
        var viaUntrustedClient = await CookieFor(KlarixApp.RandomIp(), "https");
        var direct = await CookieFor(KlarixApp.RandomIp(), null);

        Assert.Contains("secure", viaTrustedProxy!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secure", viaUntrustedClient!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secure", direct!, StringComparison.OrdinalIgnoreCase);
    }
}
