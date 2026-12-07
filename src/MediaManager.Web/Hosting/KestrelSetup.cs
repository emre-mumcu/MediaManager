using System.Net;
using System.Net.Sockets;
using MediaManager.Infrastructure.Security;

namespace MediaManager.Web.Hosting;

/// <summary>Kestrel dinleme adresleri, port seçimi ve HTTPS (ADR-0005, ADR-0025; İB 5.8).</summary>
internal static class KestrelSetup
{
    /// <summary>
    /// Yerel ağa açıkken bütün arayüzler (<c>0.0.0.0</c> ve <c>::</c>), değilse yalnızca bu bilgisayar. Hangi durumda olursa
    /// olsun <c>LocalNetworkOnlyMiddleware</c> yerel ağ dışındaki istekleri reddeder.
    /// </summary>
    internal static IReadOnlyList<IPAddress> ListenAddresses(bool localNetwork) => (localNetwork, Socket.OSSupportsIPv6) switch
    {
        (true, true) => [IPAddress.Any, IPAddress.IPv6Any],
        (true, false) => [IPAddress.Any],
        (false, true) => [IPAddress.Loopback, IPAddress.IPv6Loopback],
        (false, false) => [IPAddress.Loopback],
    };

    /// <summary>
    /// Bütün dinleyiciler HTTPS'tir; HTTP dinlenmez. Sertifika yerel kök sertifikayla imzalıdır ve gerekirse açılışta
    /// yenilenir (<see cref="ServerCertificates"/>). Sertifika Kestrel gerçekten başlarken yüklenir; bellekte çalışan test
    /// sunucusu sertifika üretmez.
    /// </summary>
    public static ListenSettings ConfigureMediaManagerKestrel(this WebApplicationBuilder builder)
    {
        var options = builder.Configuration.GetSection(NetworkOptions.SectionName).Get<NetworkOptions>() ?? new NetworkOptions();
        var localNetwork = options.ListenOnLocalNetwork ?? !builder.Environment.IsDevelopment();
        var addresses = ListenAddresses(localNetwork);
        var productName = builder.Configuration["MediaManager:ProductName"] ?? string.Empty;

        var selection = PortSelector.Select(options.Port, port => TcpPortProbe.IsFree(addresses, port));

        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            var certificates = kestrel.ApplicationServices.GetRequiredService<ServerCertificates>();
            foreach (var address in addresses)
            {
                kestrel.Listen(address, selection.Port, listen => listen.UseHttps(certificates.GetServerCertificate(productName)));
            }
        });

        return new ListenSettings(selection, localNetwork);
    }
}
