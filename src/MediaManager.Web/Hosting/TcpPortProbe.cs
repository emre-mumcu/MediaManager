using System.Net;
using System.Net.Sockets;

namespace MediaManager.Web.Hosting;

/// <summary>Bir portun verilen adreslerin tamamında dinlenebilir olup olmadığını, gerçekten bağlanarak sınar.</summary>
internal static class TcpPortProbe
{
    public static bool IsFree(IEnumerable<IPAddress> addresses, int port)
    {
        foreach (var address in addresses)
        {
            var listener = new TcpListener(address, port) { ExclusiveAddressUse = true };
            try
            {
                listener.Start();
            }
            catch (SocketException exception) when (exception.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
            {
                // AccessDenied: Windows'un ayırdığı (ör. Hyper-V) port aralıkları da kullanılamaz sayılır.
                return false;
            }
            finally
            {
                listener.Stop();
            }
        }

        return true;
    }
}
