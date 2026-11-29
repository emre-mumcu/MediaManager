using MediaManager.Domain.Common;
using MediaManager.Domain.Playback;

namespace MediaManager.Domain.Tests.Playback;

/// <summary>P0 §7: %5 altı "Devam Et"e eklenmez, %5–90 arası konum kaydedilir, %90 ve üstü izlendi.</summary>
public sealed class UserItemDataTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 20, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Film = TimeSpan.FromMinutes(100);

    [Theory]
    [InlineData(0, ProgressOutcome.BelowResumeThreshold)]
    [InlineData(4.99, ProgressOutcome.BelowResumeThreshold)]   // %4.99
    [InlineData(5, ProgressOutcome.InProgress)]                // tam %5
    [InlineData(50, ProgressOutcome.InProgress)]
    [InlineData(89.99, ProgressOutcome.InProgress)]
    [InlineData(90, ProgressOutcome.Completed)]                // tam %90
    [InlineData(100, ProgressOutcome.Completed)]
    [InlineData(130, ProgressOutcome.Completed)]               // süreyi aşan konum
    public void Thresholds_decide_the_outcome(double minutes, ProgressOutcome expected)
    {
        var data = New();

        var outcome = data.ReportProgress(TimeSpan.FromMinutes(minutes), Film, WatchThresholds.Default, Now);

        Assert.Equal(expected, outcome);
    }

    [Fact]
    public void In_progress_position_is_stored_with_time()
    {
        var data = New();

        data.ReportProgress(TimeSpan.FromMinutes(42), Film, WatchThresholds.Default, Now);

        Assert.Equal((TimeSpan.FromMinutes(42).Ticks, false, 0, (DateTime?)Now), (data.PositionTicks, data.IsPlayed, data.PlayCount, data.LastPlayedAt));
    }

    [Fact]
    public void Below_threshold_never_adds_progress()
    {
        var data = New();

        data.ReportProgress(TimeSpan.FromMinutes(3), Film, WatchThresholds.Default, Now);

        Assert.Equal(0, data.PositionTicks);
        Assert.Null(data.LastPlayedAt);
    }

    [Fact]
    public void Seeking_back_below_threshold_clears_existing_progress()
    {
        var data = New();
        data.ReportProgress(TimeSpan.FromMinutes(40), Film, WatchThresholds.Default, Now);

        data.ReportProgress(TimeSpan.FromMinutes(1), Film, WatchThresholds.Default, Now.AddMinutes(1));

        Assert.Equal(0, data.PositionTicks);
    }

    [Fact]
    public void Completion_marks_played_resets_position_and_counts_once()
    {
        var data = New();
        data.ReportProgress(TimeSpan.FromMinutes(80), Film, WatchThresholds.Default, Now);

        data.ReportProgress(TimeSpan.FromMinutes(91), Film, WatchThresholds.Default, Now.AddMinutes(11));
        data.ReportProgress(TimeSpan.FromMinutes(95), Film, WatchThresholds.Default, Now.AddMinutes(15)); // aynı izlemenin devamı
        data.ReportProgress(TimeSpan.FromMinutes(100), Film, WatchThresholds.Default, Now.AddMinutes(20));

        Assert.True(data.IsPlayed);
        Assert.Equal(0, data.PositionTicks);
        Assert.Equal(1, data.PlayCount);
    }

    [Fact]
    public void Rewatching_counts_again()
    {
        var data = New();
        data.ReportProgress(TimeSpan.FromMinutes(95), Film, WatchThresholds.Default, Now);

        data.ReportProgress(TimeSpan.FromMinutes(30), Film, WatchThresholds.Default, Now.AddDays(1));
        data.ReportProgress(TimeSpan.FromMinutes(92), Film, WatchThresholds.Default, Now.AddDays(1).AddHours(1));

        Assert.Equal(2, data.PlayCount);
    }

    [Theory]
    [InlineData(10, 0)]
    [InlineData(10, -5)]
    [InlineData(-1, 100)]
    public void Unknown_duration_or_negative_position_is_ignored(double positionMinutes, double durationMinutes)
    {
        var data = New();

        var outcome = data.ReportProgress(TimeSpan.FromMinutes(positionMinutes), TimeSpan.FromMinutes(durationMinutes), WatchThresholds.Default, Now);

        Assert.Equal(ProgressOutcome.Ignored, outcome);
        Assert.Equal(0, data.PositionTicks);
    }

    [Fact]
    public void Custom_thresholds_are_respected()
    {
        var data = New();
        var thresholds = new WatchThresholds(0.10, 0.80);

        Assert.Equal(ProgressOutcome.BelowResumeThreshold, data.ReportProgress(TimeSpan.FromMinutes(8), Film, thresholds, Now));
        Assert.Equal(ProgressOutcome.Completed, data.ReportProgress(TimeSpan.FromMinutes(80), Film, thresholds, Now));
    }

    [Theory]
    [InlineData(0, 0.9)]
    [InlineData(0.9, 0.9)]
    [InlineData(0.5, 0.4)]
    [InlineData(0.05, 1.01)]
    public void Invalid_thresholds_are_rejected(double resume, double completed) =>
        Assert.Throws<DomainException>(() => new WatchThresholds(resume, completed));

    private static UserItemData New() => new(Guid.CreateVersion7(), Guid.CreateVersion7());
}
