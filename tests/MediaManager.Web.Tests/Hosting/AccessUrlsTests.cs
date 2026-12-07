using System.Net;
using MediaManager.Web.Hosting;

namespace MediaManager.Web.Tests.Hosting;

public sealed class AccessUrlsTests
{
    private static readonly IPAddress[] Addresses =
    [
        IPAddress.Loopback,
        IPAddress.IPv6Loopback,
        IPAddress.Parse("192.168.0.89"),
        IPAddress.Parse("fe80::1"),
        IPAddress.Parse("192.168.0.89"),
    ];

    [Fact]
    public void Only_localhost_when_not_on_local_network()
    {
        Assert.Equal(["https://localhost:11977"], AccessUrls.Build(11977, localNetwork: false, Addresses));
    }

    [Fact]
    public void Adds_distinct_non_loopback_ipv4_addresses_on_local_network()
    {
        Assert.Equal(
            ["https://localhost:12977", "https://192.168.0.89:12977"],
            AccessUrls.Build(12977, localNetwork: true, Addresses));
    }

    [Fact]
    public void Setup_url_points_to_wizard()
    {
        Assert.Equal("https://localhost:11977/setup", AccessUrls.Setup(11977));
    }
}
