using MediaManager.Application.Artworks;

namespace MediaManager.Application.Tests.Artworks;

/// <summary>P0 §6: kapak karesi varsayılan 1. dakika; kısa videolarda %10; siyah/tek renk kareler atlanır.</summary>
public sealed class FrameSelectionPolicyTests
{
    [Theory]
    [InlineData(5400, 60, 60)]   // 90 dk film → 1. dakika
    [InlineData(120, 60, 60)]    // tam 2 dk → 1. dakika
    [InlineData(119, 60, 11.9)]  // 2 dk'dan kısa → %10
    [InlineData(30, 60, 3)]
    [InlineData(5400, 300, 300)] // yapılandırılmış 5. dakika
    [InlineData(200, 300, 20)]   // yapılandırılmış nokta videodan uzunsa → %10
    public void Starting_point(double durationSeconds, int frameSeconds, double expectedSeconds) =>
        Assert.Equal(
            TimeSpan.FromSeconds(expectedSeconds),
            FrameSelectionPolicy.StartingPoint(TimeSpan.FromSeconds(durationSeconds), frameSeconds));

    [Fact]
    public void Candidates_for_a_feature_film_follow_the_documented_order()
    {
        var candidates = FrameSelectionPolicy.Candidates(TimeSpan.FromMinutes(100), 60);

        Assert.Equal(
            [TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(75), TimeSpan.FromSeconds(90), TimeSpan.FromSeconds(120), TimeSpan.FromMinutes(25), TimeSpan.FromMinutes(50)],
            candidates);
    }

    [Fact]
    public void Candidates_never_exceed_the_duration_and_are_distinct()
    {
        var duration = TimeSpan.FromSeconds(40);

        var candidates = FrameSelectionPolicy.Candidates(duration, 60);

        Assert.All(candidates, time => Assert.True(time < duration - TimeSpan.FromSeconds(1)));
        Assert.Equal(candidates.Count, candidates.Distinct().Count());
        Assert.Equal(TimeSpan.FromSeconds(4), candidates[0]);
    }

    [Fact]
    public void Very_short_video_still_has_one_candidate() =>
        Assert.Equal([TimeSpan.Zero], FrameSelectionPolicy.Candidates(TimeSpan.FromMilliseconds(500), 60));

    [Theory]
    [InlineData(5, 30, false)]   // siyah
    [InlineData(19.9, 30, false)]
    [InlineData(120, 2, false)]  // tek renk (ör. gri jenerik arka planı)
    [InlineData(20, 6, true)]
    [InlineData(110, 45, true)]
    public void Black_and_flat_frames_are_rejected(double meanLuma, double deviation, bool expected) =>
        Assert.Equal(expected, FrameSelectionPolicy.IsUsable(new FrameStatistics(meanLuma, deviation)));
}
