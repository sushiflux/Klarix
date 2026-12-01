using System.Net;
using System.Net.Sockets;
using Klarix.Api.Security;

namespace Klarix.Api.Tests.Security;

// SSRF guard for the FinTS URL (review wave 6 MEDIUM 6, pentest M1): which addresses a bank
// connection may reach, and how a host name is checked.
public class FinTsAddressPolicyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("1.1.1.1")]
    [InlineData("193.150.166.1")]
    [InlineData("2a00:1450:4001:82b::200e")]
    [InlineData("64:ff9b::808:808")]          // NAT64 of 8.8.8.8
    [InlineData("::ffff:8.8.8.8")]            // IPv4-mapped public
    public void Public_addresses_are_allowed(string ip)
    {
        Assert.Equal(FinTsAddressClass.Public, FinTsAddressPolicy.Classify(IPAddress.Parse(ip)));
        Assert.True(FinTsAddressPolicy.IsAllowed(IPAddress.Parse(ip), allowInternal: false));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.10.20.30")]
    [InlineData("::1")]
    [InlineData("10.0.0.1")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.254")]
    [InlineData("192.168.0.1")]
    [InlineData("169.254.1.1")]
    [InlineData("100.64.0.1")]
    [InlineData("fe80::1")]
    [InlineData("fc00::1")]
    [InlineData("fd12:3456::1")]
    [InlineData("::ffff:127.0.0.1")]          // IPv4-mapped loopback
    [InlineData("::ffff:192.168.0.10")]
    [InlineData("64:ff9b::a00:1")]            // NAT64 of 10.0.0.1
    [InlineData("2002:c0a8:0101::1")]         // 6to4 of 192.168.1.1
    public void Internal_addresses_are_refused_unless_the_operator_allows_them(string ip)
    {
        var address = IPAddress.Parse(ip);
        Assert.Equal(FinTsAddressClass.Internal, FinTsAddressPolicy.Classify(address));
        Assert.False(FinTsAddressPolicy.IsAllowed(address, allowInternal: false));
        Assert.True(FinTsAddressPolicy.IsAllowed(address, allowInternal: true));
    }

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("224.0.0.1")]
    [InlineData("239.255.255.250")]
    [InlineData("ff02::1")]
    [InlineData("255.255.255.255")]
    [InlineData("240.0.0.1")]
    [InlineData("192.0.2.10")]                // documentation
    [InlineData("198.51.100.10")]
    [InlineData("203.0.113.10")]
    [InlineData("198.18.0.1")]                // benchmarking
    [InlineData("2001:db8::1")]               // documentation
    [InlineData("169.254.169.254")]           // cloud metadata
    [InlineData("fd00:ec2::254")]
    [InlineData("100.100.100.200")]
    [InlineData("::ffff:169.254.169.254")]
    public void Unspecified_multicast_reserved_and_metadata_addresses_are_always_refused(string ip)
    {
        var address = IPAddress.Parse(ip);
        Assert.Equal(FinTsAddressClass.Blocked, FinTsAddressPolicy.Classify(address));
        Assert.False(FinTsAddressPolicy.IsAllowed(address, allowInternal: true));
    }

    private static FinTsAddressGuard Guard(bool allowPrivate, params (string Host, string[] Ips)[] dns) =>
        new(allowPrivate, (host, _) =>
        {
            var hit = dns.FirstOrDefault(d => d.Host == host);
            return hit.Ips is null
                ? Task.FromException<IPAddress[]>(new SocketException((int)SocketError.HostNotFound))
                : Task.FromResult(hit.Ips.Select(IPAddress.Parse).ToArray());
        });

    [Fact]
    public async Task A_host_resolving_to_a_public_address_passes()
    {
        var guard = Guard(false, ("fints.bank.example", ["193.150.166.1"]));
        Assert.Null(await guard.CheckUrlAsync("https://fints.bank.example/fints", Ct));
    }

    [Fact]
    public async Task A_host_resolving_to_loopback_is_refused_with_url_not_allowed_naming_only_the_host()
    {
        var guard = Guard(false, ("evil.example", ["127.0.0.1"]));
        var error = await guard.CheckUrlAsync("https://evil.example:8443/secret/path?pin=1", Ct);

        Assert.NotNull(error);
        Assert.Equal("bank.url_not_allowed", error.Code);
        Assert.Contains("evil.example", error.Message.ToString());
        Assert.DoesNotContain("8443", error.Message.ToString());
        Assert.DoesNotContain("/secret", error.Message.ToString());
    }

    [Fact]
    public async Task A_host_with_one_public_and_one_internal_address_is_refused_as_a_whole()
    {
        var guard = Guard(false, ("mixed.example", ["193.150.166.1", "10.0.0.5"]));
        Assert.NotNull(await guard.CheckUrlAsync("https://mixed.example/", Ct));
    }

    [Fact]
    public async Task An_unresolvable_name_gets_the_same_code_and_text_as_an_internal_address()
    {
        var guard = Guard(false, ("internal.example", ["192.168.1.10"]));
        var internalError = await guard.CheckUrlAsync("https://internal.example/", Ct);
        var unknownError  = await guard.CheckUrlAsync("https://unknown.example/", Ct);

        Assert.NotNull(internalError);
        Assert.NotNull(unknownError);
        Assert.Equal(internalError.Code, unknownError.Code);
        Assert.Equal(internalError.Message.ToString().Replace("internal.example", "X"), unknownError.Message.ToString().Replace("unknown.example", "X"));
    }

    [Theory]
    [InlineData("https://127.0.0.1/")]
    [InlineData("https://[::1]:443/")]
    [InlineData("https://169.254.169.254/latest/meta-data/")]
    [InlineData("https://0x7f000001/")]       // hex notation of 127.0.0.1
    [InlineData("https://2130706433/")]       // decimal notation of 127.0.0.1
    [InlineData("https://0177.0.0.1/")]       // octal notation
    public async Task Ip_literals_are_checked_directly_in_every_notation(string url)
    {
        // The resolver would answer "public" for anything: a literal must never reach it.
        var guard = new FinTsAddressGuard(false, (_, _) => Task.FromResult(new[] { IPAddress.Parse("193.150.166.1") }));
        var error = await guard.CheckUrlAsync(url, Ct);
        Assert.NotNull(error);
        Assert.Equal("bank.url_not_allowed", error.Code);
    }

    [Fact]
    public async Task The_escape_hatch_allows_private_but_never_metadata_addresses()
    {
        var guard = Guard(true, ("gateway.lan", ["192.168.0.20"]), ("meta.example", ["169.254.169.254"]));
        Assert.Null(await guard.CheckUrlAsync("https://gateway.lan/fints", Ct));
        Assert.Null(await guard.CheckUrlAsync("https://127.0.0.1:1/fints", Ct));
        Assert.NotNull(await guard.CheckUrlAsync("https://meta.example/", Ct));
        Assert.NotNull(await guard.CheckUrlAsync("https://0.0.0.0/", Ct));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("false", false)]
    [InlineData("TRUE", true)]
    [InlineData("true", true)]
    [InlineData("yes", false)]
    public void The_escape_hatch_is_off_unless_set_to_true(string? value, bool expected)
    {
        var guard = new FinTsAddressGuard(Support.TestConfig.Of(("FINTS_ALLOW_PRIVATE_HOSTS", value)));
        Assert.Equal(expected, guard.AllowPrivateHosts);
    }
}
