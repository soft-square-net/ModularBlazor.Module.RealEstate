using System.Net;
using System.Net.Sockets;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

/// <summary>Which addresses a source may resolve to: public ones only, unless the host allows more. Keeps the importer from being a way to reach the host's own network.</summary>
public static class AddressRules
{
    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.None)) return false;
        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
            return !(bytes[0] == 10
                || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || (bytes[0] == 169 && bytes[1] == 254)            // link-local, cloud metadata
                || (bytes[0] == 100 && bytes[1] is >= 64 and <= 127) // carrier-grade NAT
                || bytes[0] == 0
                || bytes[0] >= 224);                                // multicast and reserved
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
            return !(address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast || (bytes[0] & 0xFE) == 0xFC); // fc00::/7
        return false;
    }
}
