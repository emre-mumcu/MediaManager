using System.Net;
using MediaManager.Web.Security;

namespace MediaManager.Web.Tests.Security;

/// <summary>Risks.md S4 test matrisi (Roadmap Phase 2 kabul kriteri).</summary>
public sealed class LocalNetworkPolicyTests
{
    private static readonly IPNetwork HomePrefix = IPNetwork.Parse("2a02:1234:5678:9a00::/64");

    private readonly LocalNetworkPolicy _policy = new(() => [HomePrefix]);

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.5.6.7")]
    [InlineData("10.0.0.15")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.254")]
    [InlineData("192.168.1.42")]
    [InlineData("169.254.10.20")]
    public void Private_and_loopback_ipv4_is_allowed(string address) =>
        Assert.True(_policy.IsAllowed(IPAddress.Parse(address)));

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("172.15.255.255")]
    [InlineData("172.32.0.1")]
    [InlineData("100.64.0.1")]
    [InlineData("192.169.0.1")]
    [InlineData("0.0.0.0")]
    [InlineData("224.0.0.1")]
    public void Public_multicast_and_unspecified_ipv4_is_rejected(string address) =>
        Assert.False(_policy.IsAllowed(IPAddress.Parse(address)));

    [Theory]
    [InlineData("::ffff:192.168.1.10", true)]
    [InlineData("::ffff:127.0.0.1", true)]
    [InlineData("::ffff:8.8.8.8", false)]
    public void Ipv4_mapped_ipv6_is_evaluated_as_ipv4(string address, bool expected) =>
        Assert.Equal(expected, _policy.IsAllowed(IPAddress.Parse(address)));

    [Theory]
    [InlineData("::1")]
    [InlineData("fd12:3456:789a::1")]
    [InlineData("fc00::1")]
    [InlineData("fe80::1c2b:3d4e:5f60:7182")]
    public void Ipv6_loopback_ula_and_link_local_is_allowed(string address) =>
        Assert.True(_policy.IsAllowed(IPAddress.Parse(address)));

    [Fact]
    public void Global_ipv6_in_server_prefix_is_allowed() =>
        Assert.True(_policy.IsAllowed(IPAddress.Parse("2a02:1234:5678:9a00:aaaa:bbbb:cccc:dddd")));

    [Theory]
    [InlineData("2a02:1234:5678:9a01::1")]
    [InlineData("2001:4860:4860::8888")]
    [InlineData("ff02::1")]
    [InlineData("::")]
    public void Global_ipv6_outside_server_prefix_multicast_and_unspecified_is_rejected(string address) =>
        Assert.False(_policy.IsAllowed(IPAddress.Parse(address)));

    [Fact]
    public void Unknown_remote_address_is_rejected() =>
        Assert.False(_policy.IsAllowed(null));

    [Fact]
    public void Server_prefixes_are_reevaluated_on_every_call()
    {
        IReadOnlyList<IPNetwork> prefixes = [];
        var policy = new LocalNetworkPolicy(() => prefixes);
        var address = IPAddress.Parse("2a02:1234:5678:9a00::50");

        Assert.False(policy.IsAllowed(address));
        prefixes = [HomePrefix];
        Assert.True(policy.IsAllowed(address));
    }
}
