using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace MediaManager.Web.Security;

/// <summary>
/// Sunucunun etkin ağ arayüzlerindeki global IPv6 adreslerinin öneklerini tutar (Risks.md S4).
/// Evdeki cihazlar sunucuya global IPv6 adresiyle bağlanabildiği için bu önekler yerel kabul edilir.
/// Ağ adresleri değiştiğinde liste yenilenir.
/// </summary>
internal sealed class ServerIpv6Prefixes : IDisposable
{
    /// <summary>
    /// Bu değerden geniş önekler güvenilmez (ör. hatalı yapılandırma veya Teredo /32).
    /// Ev ağlarında tipik önek /64'tür.
    /// </summary>
    internal const int MinimumTrustedPrefixLength = 48;

    private volatile IReadOnlyList<IPNetwork> _current;

    public ServerIpv6Prefixes()
    {
        _current = Discover();
        NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged;
    }

    public IReadOnlyList<IPNetwork> Current() => _current;

    public void Dispose() => NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged;

    /// <summary>Adres ve önek uzunluğundan, adresin içinde bulunduğu ağı üretir; geniş önekleri eler.</summary>
    internal static IPNetwork? ToTrustedNetwork(IPAddress address, int prefixLength)
    {
        if (address.AddressFamily != AddressFamily.InterNetworkV6
            || address.IsIPv6LinkLocal
            || IPAddress.IsLoopback(address)
            || prefixLength is < MinimumTrustedPrefixLength or > 128)
        {
            return null;
        }

        var bytes = address.GetAddressBytes();
        for (var bit = prefixLength; bit < bytes.Length * 8; bit++)
        {
            bytes[bit / 8] &= (byte)~(0x80 >> (bit % 8));
        }

        return new IPNetwork(new IPAddress(bytes), prefixLength);
    }

    private void OnNetworkAddressChanged(object? sender, EventArgs e) => _current = Discover();

    private static IReadOnlyList<IPNetwork> Discover() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(nic => nic.OperationalStatus == OperationalStatus.Up)
            .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
            .Select(unicast => ToTrustedNetwork(unicast.Address, unicast.PrefixLength))
            .OfType<IPNetwork>()
            .Distinct()
            .ToList();
}
