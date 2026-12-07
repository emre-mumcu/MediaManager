using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace MediaManager.Web.Hosting;

/// <summary>Kestrel'in dinlediği port ve yerel ağa açık olup olmadığı.</summary>
internal readonly record struct ListenSettings(PortSelection Port, bool LocalNetwork);

/// <summary>
/// Açılış logunda gösterilen bağlanma adresleri: her zaman <c>https://localhost:port</c>; yerel ağa açıkken ayrıca
/// loopback olmayan IPv4 adresleri. Saf mantıktır; adresler dışarıdan verilir.
/// </summary>
internal static class AccessUrls
{
    internal const string SetupPath = "/setup";

    public static IReadOnlyList<string> Build(int port, bool localNetwork, IEnumerable<IPAddress> serverAddresses)
    {
        var urls = new List<string> { Format("localhost", port) };
        if (localNetwork)
        {
            urls.AddRange(serverAddresses
                .Where(address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address))
                .Distinct()
                .Select(address => Format(address.ToString(), port)));
        }

        return urls;
    }

    public static string Setup(int port) => Format("localhost", port) + SetupPath;

    private static string Format(string host, int port) => string.Create(CultureInfo.InvariantCulture, $"https://{host}:{port}");
}
