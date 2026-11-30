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
    public void Listen_addresses_are_loopback_only_unless_the_local_network_is_enabled()
    {
        // ADR-0005, ADR-0025: yerel ağ kapalıyken (Development varsayılanı) yalnızca loopback; açıkken bütün arayüzler.
        Assert.All(KestrelSetup.ListenAddresses(localNetwork: false), address => Assert.True(IPAddress.IsLoopback(address)));
        Assert.Contains(IPAddress.Loopback, KestrelSetup.ListenAddresses(localNetwork: false));
        Assert.Contains(IPAddress.Any, KestrelSetup.ListenAddresses(localNetwork: true));
        Assert.DoesNotContain(KestrelSetup.ListenAddresses(localNetwork: true), IPAddress.IsLoopback);
    }
}
