using System.Net;
using System.Net.Sockets;

namespace Klarix.Api.Security;

public static class ClientIp
{
    // Rate-limit partition key for the calling client. IPv4 addresses count individually; IPv6
    // addresses are collapsed to their /64 prefix because a single subscriber usually gets a
    // whole /64 and could otherwise rotate through billions of addresses to dodge the limit.
    // RemoteIpAddress is only trustworthy because UseForwardedHeaders accepts X-Forwarded-For
    // from configured proxies alone (see Program.cs).
    public static string PartitionKey(HttpContext ctx)
    {
        var ip = ctx.Connection.RemoteIpAddress;
        if (ip is null) return "unknown";
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily != AddressFamily.InterNetworkV6) return ip.ToString();

        var bytes = ip.GetAddressBytes();
        for (var i = 8; i < 16; i++) bytes[i] = 0;
        return new IPAddress(bytes) + "/64";
    }

    // Plain address for audit fields (refresh token CreatedByIp etc.).
    public static string Address(HttpContext ctx)
    {
        var ip = ctx.Connection.RemoteIpAddress;
        if (ip is null) return "unknown";
        return ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4().ToString() : ip.ToString();
    }
}
