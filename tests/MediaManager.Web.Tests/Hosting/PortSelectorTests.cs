using MediaManager.Web.Hosting;

namespace MediaManager.Web.Tests.Hosting;

public sealed class PortSelectorTests
{
    [Fact]
    public void Candidates_follow_the_documented_sequence()
    {
        Assert.Equal([11977, 12977, 13977, 14977, 15977, 16977, 17977, 18977, 19977], PortSelector.Candidates());
    }

    [Fact]
    public void Default_port_is_used_when_free()
    {
        var selection = PortSelector.Select(pinnedPort: null, isFree: _ => true);

        Assert.Equal(new PortSelection(11977, IsFallback: false), selection);
    }

    [Fact]
    public void Falls_back_to_next_free_candidate()
    {
        var busy = new HashSet<int> { 11977, 12977 };

        var selection = PortSelector.Select(pinnedPort: null, isFree: port => !busy.Contains(port));

        Assert.Equal(new PortSelection(13977, IsFallback: true), selection);
    }

    [Fact]
    public void Fails_with_clear_message_when_every_candidate_is_busy()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => PortSelector.Select(pinnedPort: null, isFree: _ => false));

        Assert.Contains("19977", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Pinned_port_is_used_without_trying_candidates()
    {
        var probed = new List<int>();

        var selection = PortSelector.Select(pinnedPort: 8443, isFree: port => { probed.Add(port); return true; });

        Assert.Equal(new PortSelection(8443, IsFallback: false), selection);
        Assert.Equal([8443], probed);
    }

    [Fact]
    public void Busy_pinned_port_fails_instead_of_falling_back()
    {
        var probed = new List<int>();

        var exception = Assert.Throws<InvalidOperationException>(
            () => PortSelector.Select(pinnedPort: 11977, isFree: port => { probed.Add(port); return false; }));

        Assert.Equal([11977], probed);
        Assert.Contains("11977", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(65536)]
    public void Pinned_port_outside_valid_range_is_rejected(int port)
    {
        Assert.Throws<InvalidOperationException>(() => PortSelector.Select(port, isFree: _ => true));
    }
}
