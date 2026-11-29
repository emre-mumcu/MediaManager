using System.Text.Json;
using MediaManager.Infrastructure.Processes;
using MediaManager.Testing;

namespace MediaManager.Infrastructure.Tests.Testing;

/// <summary>Sentetik medya üreticisinin profilleri doğru ürettiğini FFprobe ile doğrular (Phase 2 kabul kriteri).</summary>
public sealed class SyntheticMediaTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new("mm-media-");
    private readonly WindowsJobObject _jobObject = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(SyntheticProfile.Mp4H264Aac, "video:h264:yuv420p", "audio:aac")]
    [InlineData(SyntheticProfile.MkvH264Ac3, "video:h264:yuv420p", "audio:ac3")]
    [InlineData(SyntheticProfile.MkvHevc10BitWithSubtitle, "video:hevc:yuv420p10le", "audio:aac", "subtitle:subrip:tur")]
    [InlineData(SyntheticProfile.MkvMultiAudio, "video:h264:yuv420p", "audio:aac:tur", "audio:aac:eng")]
    [InlineData(SyntheticProfile.BlackFirstHalf, "video:h264:yuv420p", "audio:aac")]
    public async Task Profile_produces_expected_streams(SyntheticProfile profile, params string[] expectedStreams)
    {
        using var generator = SyntheticMediaGenerator.TryCreate();
        Assert.SkipWhen(generator is null, FfmpegTestEnvironment.SkipReason);

        var file = await generator.CreateAsync(profile, _directory.Path, "örnek film (2026)", TimeSpan.FromSeconds(4), Ct);

        var streams = await ProbeStreamsAsync(file);
        foreach (var expected in expectedStreams)
        {
            Assert.Contains(streams, actual => actual.StartsWith(expected, StringComparison.Ordinal));
        }

        Assert.Equal(expectedStreams.Length, streams.Count);
    }

    [Fact]
    public async Task Long_black_first_half_video_is_generated_quickly()
    {
        using var generator = SyntheticMediaGenerator.TryCreate();
        Assert.SkipWhen(generator is null, FfmpegTestEnvironment.SkipReason);

        // 1. dakikadaki karenin siyah olduğu 150 sn'lik video (Phase 3 kapak karesi testleri için).
        var file = await generator.CreateAsync(SyntheticProfile.BlackFirstHalf, _directory.Path, "siyah-baslangic", TimeSpan.FromSeconds(150), Ct);

        Assert.InRange(await ProbeDurationSecondsAsync(file), 149, 151);
    }

    [Fact]
    public async Task Truncated_file_is_reported_as_broken_by_ffprobe()
    {
        using var generator = SyntheticMediaGenerator.TryCreate();
        Assert.SkipWhen(generator is null, FfmpegTestEnvironment.SkipReason);

        var file = await generator.CreateTruncatedAsync(_directory.Path, "bozuk", Ct);

        var result = await RunFfprobeAsync(["-v", "error", "-show_format", file]);
        Assert.False(result.Succeeded, "Kesik dosya hatasız okundu.");
        Assert.Contains("moov atom not found", result.StandardError, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        _jobObject.Dispose();
        _directory.Dispose();
    }

    private async Task<List<string>> ProbeStreamsAsync(string file)
    {
        var result = await RunFfprobeAsync(["-v", "error", "-show_entries", "stream=codec_type,codec_name,pix_fmt:stream_tags=language", "-of", "json", file]);
        Assert.True(result.Succeeded, result.StandardError);

        using var json = JsonDocument.Parse(result.StandardOutput);
        return json.RootElement.GetProperty("streams").EnumerateArray()
            .Select(stream =>
            {
                var parts = new List<string> { stream.GetProperty("codec_type").GetString()!, stream.GetProperty("codec_name").GetString()! };
                if (stream.TryGetProperty("pix_fmt", out var pixelFormat))
                {
                    parts.Add(pixelFormat.GetString()!);
                }

                if (stream.TryGetProperty("tags", out var tags) && tags.TryGetProperty("language", out var language))
                {
                    parts.Add(language.GetString()!);
                }

                return string.Join(':', parts);
            })
            .ToList();
    }

    private async Task<double> ProbeDurationSecondsAsync(string file)
    {
        var result = await RunFfprobeAsync(["-v", "error", "-show_entries", "format=duration", "-of", "default=nw=1:nk=1", file]);
        return double.Parse(result.StandardOutput.Trim(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private Task<ProcessResult> RunFfprobeAsync(IEnumerable<string> arguments) =>
        new ProcessRunner(_jobObject).RunAsync(FfmpegTestEnvironment.FfprobePath!, arguments, TimeSpan.FromSeconds(30), Ct);
}
