using System.Net;
using System.Net.Sockets;

namespace Klarix.Api.Security;

public enum FinTsAddressClass
{
    // A public Internet address: always allowed.
    Public,
    // Loopback, private (RFC 1918, fc00::/7), link-local, CGNAT: allowed only with the operator
    // escape hatch FINTS_ALLOW_PRIVATE_HOSTS=true (a bank test server or FinTS gateway at home).
    Internal,
    // Never allowed: unspecified, multicast, broadcast, reserved/documentation ranges and the
    // cloud metadata addresses.
    Blocked,
}

// Which addresses the server may open a FinTS connection to. The bank URL is chosen by every
// signed-in user, so without this check the server could be pointed at its own loopback services,
// the home network or a cloud metadata endpoint (SSRF), and the distinct failure codes would turn
// the sync into a port scanner. Pure functions; the DNS side lives in FinTsAddressGuard.
public static class FinTsAddressPolicy
{
    private static readonly IPAddress[] MetadataAddresses =
    [
        IPAddress.Parse("169.254.169.254"),   // AWS, Azure, GCP, OpenStack, ...
        IPAddress.Parse("100.100.100.200"),   // Alibaba Cloud
        IPAddress.Parse("fd00:ec2::254"),     // AWS IPv6
    ];

    private static readonly (IPNetwork Net, FinTsAddressClass Class)[] V4Ranges =
    [
        (IPNetwork.Parse("0.0.0.0/8"),          FinTsAddressClass.Blocked),   // "this network", unspecified
        (IPNetwork.Parse("10.0.0.0/8"),         FinTsAddressClass.Internal),
        (IPNetwork.Parse("100.64.0.0/10"),      FinTsAddressClass.Internal),  // CGNAT
        (IPNetwork.Parse("127.0.0.0/8"),        FinTsAddressClass.Internal),  // loopback
        (IPNetwork.Parse("169.254.0.0/16"),     FinTsAddressClass.Internal),  // link-local
        (IPNetwork.Parse("172.16.0.0/12"),      FinTsAddressClass.Internal),
        (IPNetwork.Parse("192.0.0.0/24"),       FinTsAddressClass.Blocked),   // IETF protocol assignments
        (IPNetwork.Parse("192.0.2.0/24"),       FinTsAddressClass.Blocked),   // documentation
        (IPNetwork.Parse("192.88.99.0/24"),     FinTsAddressClass.Blocked),   // 6to4 relay anycast (deprecated)
        (IPNetwork.Parse("192.168.0.0/16"),     FinTsAddressClass.Internal),
        (IPNetwork.Parse("198.18.0.0/15"),      FinTsAddressClass.Blocked),   // benchmarking
        (IPNetwork.Parse("198.51.100.0/24"),    FinTsAddressClass.Blocked),   // documentation
        (IPNetwork.Parse("203.0.113.0/24"),     FinTsAddressClass.Blocked),   // documentation
        (IPNetwork.Parse("224.0.0.0/4"),        FinTsAddressClass.Blocked),   // multicast
        (IPNetwork.Parse("240.0.0.0/4"),        FinTsAddressClass.Blocked),   // reserved, incl. 255.255.255.255
    ];

    private static readonly IPNetwork V6Global       = IPNetwork.Parse("2000::/3");
    private static readonly IPNetwork V6SpecialBlock = IPNetwork.Parse("2001::/23");   // IANA special purpose (Teredo, ORCHID, ...)
    private static readonly IPNetwork V6Doc          = IPNetwork.Parse("2001:db8::/32");
    private static readonly IPNetwork V6SixToFour    = IPNetwork.Parse("2002::/16");
    private static readonly IPNetwork V6Nat64        = IPNetwork.Parse("64:ff9b::/96");
    private static readonly IPNetwork V6UniqueLocal  = IPNetwork.Parse("fc00::/7");
    private static readonly IPNetwork V6LinkLocal    = IPNetwork.Parse("fe80::/10");
    private static readonly IPNetwork V6Multicast    = IPNetwork.Parse("ff00::/8");

    public static FinTsAddressClass Classify(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (MetadataAddresses.Any(m => m.Equals(address))) return FinTsAddressClass.Blocked;

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            foreach (var (net, cls) in V4Ranges)
                if (net.Contains(address)) return cls;
            return FinTsAddressClass.Public;
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6) return FinTsAddressClass.Blocked;

        if (address.Equals(IPAddress.IPv6None) || address.Equals(IPAddress.IPv6Any)) return FinTsAddressClass.Blocked;
        if (address.Equals(IPAddress.IPv6Loopback)) return FinTsAddressClass.Internal;
        if (V6Multicast.Contains(address)) return FinTsAddressClass.Blocked;
        if (V6LinkLocal.Contains(address)) return FinTsAddressClass.Internal;
        if (V6UniqueLocal.Contains(address)) return FinTsAddressClass.Internal;
        // Embedded IPv4 (NAT64, 6to4): the IPv4 address inside decides.
        if (V6Nat64.Contains(address)) return Classify(new IPAddress(address.GetAddressBytes()[12..16]));
        if (V6SixToFour.Contains(address)) return Classify(new IPAddress(address.GetAddressBytes()[2..6]));
        if (V6Doc.Contains(address) || V6SpecialBlock.Contains(address)) return FinTsAddressClass.Blocked;
        // Everything outside global unicast (IPv4-compatible, site-local, unassigned) is reserved.
        return V6Global.Contains(address) ? FinTsAddressClass.Public : FinTsAddressClass.Blocked;
    }

    public static bool IsAllowed(IPAddress address, bool allowInternal) => Classify(address) switch
    {
        FinTsAddressClass.Public   => true,
        FinTsAddressClass.Internal => allowInternal,
        _                          => false,
    };
}

// Thrown when a FinTS target is refused (does not resolve, or resolves to an address that is not
// allowed). The message is safe to show; it deliberately does not say which of the two it was.
public sealed class FinTsAddressRefusedException(string host) : Exception(FinTsAddressGuard.RefusedMessage(host))
{
    public string Host { get; } = host;
}

// Resolves a FinTS host and checks every address it resolves to. Used when a bank connection is
// stored, right before each sync and by the egress proxy at connect time (FinTsEgressProxy), so a
// DNS answer that changes in between (DNS rebinding) still cannot reach an internal address.
public sealed class FinTsAddressGuard
{
    public const string AllowPrivateHostsKey = "FINTS_ALLOW_PRIVATE_HOSTS";

    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve;

    public FinTsAddressGuard(IConfiguration config, Func<string, CancellationToken, Task<IPAddress[]>>? resolve = null)
        : this(string.Equals(config[AllowPrivateHostsKey], "true", StringComparison.OrdinalIgnoreCase), resolve) { }

    public FinTsAddressGuard(bool allowPrivateHosts, Func<string, CancellationToken, Task<IPAddress[]>>? resolve = null)
    {
        AllowPrivateHosts = allowPrivateHosts;
        _resolve = resolve ?? ((host, ct) => Dns.GetHostAddressesAsync(host, ct));
    }

    public bool AllowPrivateHosts { get; }

    public static string RefusedMessage(string host) =>
        $"Die FinTS-Adresse ({host}) ist nicht zulässig: Klarix verbindet sich nur mit Bank-Servern im Internet. " +
        "Der Name muss sich zu einer öffentlichen Adresse auflösen lassen; Adressen im lokalen Netz oder auf diesem Server sind gesperrt. " +
        "Bitte die FinTS-Adresse prüfen.";

    public static AppError Refused(string host) => new(ErrorCodes.BankUrlNotAllowed, RefusedMessage(host));

    // The addresses a connection to this host may use, or null when the host is refused. Every
    // resolved address must be allowed: a name that mixes a public and an internal address is
    // refused as a whole, otherwise the internal one could be picked by the connection.
    public async Task<IPAddress[]?> ResolveAllowedAsync(string host, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(host)) return null;
        var bare = host.Trim().TrimStart('[').TrimEnd(']');

        IPAddress[] addresses;
        if (IPAddress.TryParse(bare, out var literal))
            addresses = [literal];
        else
        {
            try { addresses = await _resolve(bare, ct); }
            catch (Exception ex) when (ex is SocketException or ArgumentException) { return null; }
        }

        if (addresses.Length == 0) return null;
        return addresses.All(a => FinTsAddressPolicy.IsAllowed(a, AllowPrivateHosts)) ? addresses : null;
    }

    // Null when the URL may be used. Only the address check; the URL format (absolute https URL)
    // is validated by the caller first.
    public async Task<AppError?> CheckUrlAsync(string url, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
            return Refused("unbekannter Host");
        return await ResolveAllowedAsync(uri.Host, ct) is null ? Refused(uri.Host) : null;
    }
}
