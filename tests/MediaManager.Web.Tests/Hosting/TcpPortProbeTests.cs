using System.Net;
using System.Net.Sockets;
using MediaManager.Web.Hosting;

namespace MediaManager.Web.Tests.Hosting;

public sealed class TcpPortProbeTests
{
    [Fact]
    public void Port_in_use_is_reported_busy_and_free_after_release()
    {
        var occupant = new TcpListener(IPAddress.Loopback, 0);
        occupant.Start();
        var port = ((IPEndPoint)occupant.LocalEndpoint).Port;

        try
        {
            Assert.False(TcpPortProbe.IsFree([IPAddress.Loopback], port));
        }
        finally
        {
            occupant.Stop();
        }

        Assert.True(TcpPortProbe.IsFree([IPAddress.Loopback], port));
    }

    [Fact]
    public void Loopback_only_listen_addresses_for_phases_without_authentication()
    {
        // Risks.md S19 / ADR-0025: kimlik doğrulama gelene kadar yalnızca loopback dinlenir.
        Assert.All(KestrelSetup.ListenAddresses(), address => Assert.True(IPAddress.IsLoopback(address)));
        Assert.Contains(IPAddress.Loopback, KestrelSetup.ListenAddresses());
    }
}
