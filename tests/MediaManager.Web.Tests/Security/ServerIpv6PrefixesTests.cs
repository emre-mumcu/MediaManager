using System.Net;
using MediaManager.Web.Security;

namespace MediaManager.Web.Tests.Security;

public sealed class ServerIpv6PrefixesTests
{
    [Fact]
    public void Host_bits_are_cleared_to_form_the_network()
    {
        var network = ServerIpv6Prefixes.ToTrustedNetwork(IPAddress.Parse("2a02:1234:5678:9a00:aaaa:bbbb:cccc:dddd"), 64);

        Assert.Equal(IPNetwork.Parse("2a02:1234:5678:9a00::/64"), network);
    }

    [Fact]
    public void Non_byte_aligned_prefix_is_masked_correctly()
    {
        var network = ServerIpv6Prefixes.ToTrustedNetwork(IPAddress.Parse("2a02:1234:5678:9aff::1"), 60);

        Assert.Equal(IPNetwork.Parse("2a02:1234:5678:9af0::/60"), network);
    }

    [Theory]
    [InlineData("2001:0:5ef5:79fd::1", 32)] // Teredo gibi geniş önek
    [InlineData("2a02:1234::1", 0)]
    [InlineData("2a02:1234::1", 47)]
    public void Prefixes_broader_than_minimum_are_not_trusted(string address, int prefixLength) =>
        Assert.Null(ServerIpv6Prefixes.ToTrustedNetwork(IPAddress.Parse(address), prefixLength));

    [Theory]
    [InlineData("192.168.1.10", 24)]
    [InlineData("fe80::1", 64)]
    [InlineData("::1", 128)]
    public void Ipv4_link_local_and_loopback_addresses_are_ignored(string address, int prefixLength) =>
        Assert.Null(ServerIpv6Prefixes.ToTrustedNetwork(IPAddress.Parse(address), prefixLength));
}
