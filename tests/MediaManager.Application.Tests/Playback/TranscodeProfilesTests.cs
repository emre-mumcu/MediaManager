using MediaManager.Application.Abstractions;
using MediaManager.Application.Playback;

namespace MediaManager.Application.Tests.Playback;

/// <summary>Dönüştürme profili seçimi (İB 7.5, Architecture §6.7).</summary>
public sealed class TranscodeProfilesTests
{
    [Theory]
    [InlineData(null, 30_000, 1080, 10_000)]
    [InlineData(null, 10_000, 1080, 10_000)]
    [InlineData(null, 9_999, 720, 4_000)]
    [InlineData(null, 4_000, 720, 4_000)]
    [InlineData(null, 2_000, 480, 1_500)]
    [InlineData(null, 1_000, 480, 1_000)]
    [InlineData(null, 100, 480, 500)]
    public void Limit_picks_the_highest_profile_that_fits(long? source, int limit, int height, int bitrate) =>
        Assert.Equal(new VideoTranscode(height, bitrate), TranscodeProfiles.Choose(source, limit));

    [Theory]
    [InlineData(8_000_000L, 12_000)]
    [InlineData(1_000_000L, TranscodeProfiles.MinimumOriginalKbps)]
    [InlineData(80_000_000L, TranscodeProfiles.MaximumOriginalKbps)]
    [InlineData(null, TranscodeProfiles.DefaultOriginalKbps)]
    public void Without_a_limit_original_resolution_uses_one_and_a_half_times_the_source_bitrate(long? source, int bitrate) =>
        Assert.Equal(new VideoTranscode(null, bitrate, 4), TranscodeProfiles.Choose(source, null, burnInSubtitleIndex: 4));

    [Theory]
    [InlineData(null, null, null)]
    [InlineData(8_000, null, 8_000)]
    [InlineData(null, 4_000, 4_000)]
    [InlineData(8_000, 10_000, 8_000)]
    [InlineData(20_000, 1_500, 1_500)]
    public void Effective_limit_is_the_smaller_of_account_and_choice(int? account, int? requested, int? expected) =>
        Assert.Equal(expected, TranscodeProfiles.EffectiveLimit(account, requested));
}
