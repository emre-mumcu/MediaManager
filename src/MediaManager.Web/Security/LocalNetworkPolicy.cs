using System.Net;
using System.Net.Sockets;

namespace MediaManager.Web.Security;

/// <summary>
/// Bir isteğin yerel ağdan gelip gelmediğine karar verir (P0 §5, ADR-0005, Risks.md S4).
/// İzin verilenler: loopback, özel IPv4 aralıkları, IPv4 link-local, IPv6 ULA ve link-local,
/// ayrıca sunucunun kendi ağ arayüzleriyle aynı IPv6 önekindeki global adresler.
/// </summary>
internal sealed class LocalNetworkPolicy(Func<IReadOnlyList<IPNetwork>> serverIpv6Prefixes)
{
    private static readonly IPNetwork[] AlwaysLocalNetworks =
    [
        IPNetwork.Parse("127.0.0.0/8"),
        IPNetwork.Parse("10.0.0.0/8"),
        IPNetwork.Parse("172.16.0.0/12"),
        IPNetwork.Parse("192.168.0.0/16"),
        IPNetwork.Parse("169.254.0.0/16"),
        IPNetwork.Parse("::1/128"),
        IPNetwork.Parse("fc00::/7"),
        IPNetwork.Parse("fe80::/10"),
    ];

    public bool IsAllowed(IPAddress? remoteAddress)
    {
        if (remoteAddress is null)
        {
            return false;
        }

        var address = remoteAddress.IsIPv4MappedToIPv6 ? remoteAddress.MapToIPv4() : remoteAddress;

        if (AlwaysLocalNetworks.Any(network => network.Contains(address)))
        {
            return true;
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6
            && serverIpv6Prefixes().Any(prefix => prefix.Contains(address));
    }
}
