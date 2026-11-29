using System.Net;
using System.Net.Sockets;

namespace MediaManager.Web.Hosting;

/// <summary>Kestrel dinleme adresleri ve port seçimi (ADR-0005, ADR-0025).</summary>
internal static class KestrelSetup
{
    /// <summary>
    /// Phase 2–4: kimlik doğrulama olmadığı için yalnızca bu bilgisayardan erişilebilir (ADR-0025, Risks.md S19).
    /// Yerel ağa açılma ve HTTPS Phase 5'te (İB 5.8) eklenir.
    /// </summary>
    internal static IReadOnlyList<IPAddress> ListenAddresses() =>
        Socket.OSSupportsIPv6 ? [IPAddress.Loopback, IPAddress.IPv6Loopback] : [IPAddress.Loopback];

    public static PortSelection ConfigureMediaManagerKestrel(this WebApplicationBuilder builder)
    {
        var options = builder.Configuration.GetSection(NetworkOptions.SectionName).Get<NetworkOptions>() ?? new NetworkOptions();
        var addresses = ListenAddresses();

        var selection = PortSelector.Select(options.Port, port => TcpPortProbe.IsFree(addresses, port));

        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            foreach (var address in addresses)
            {
                kestrel.Listen(address, selection.Port);
            }
        });

        return selection;
    }
}
