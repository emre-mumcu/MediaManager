using MediaManager.Domain.Media;
using MediaManager.Infrastructure.FFmpeg;
using MediaManager.Infrastructure.Processes;
using MediaManager.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.Tests.FFmpeg;

/// <summary>Gerçek FFprobe ile sentetik dosyaların analizi; FFmpeg yoksa atlanır.</summary>
public sealed class FfprobeClientTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new("mm-probe-");
    private readonly WindowsJobObject _jobObject = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Hevc_file_with_turkish_subtitle_is_analyzed()
    {
        using var generator = SyntheticMediaGenerator.TryCreate();
        Assert.SkipWhen(generator is null, FfmpegTestEnvironment.SkipReason);
        var file = await generator.CreateAsync(SyntheticProfile.MkvHevc10BitWithSubtitle, _directory.Path, "Işık (2026)", TimeSpan.FromSeconds(4), Ct);

        var result = await CreateClient().ProbeAsync(file, Ct);

        Assert.True(result.Succeeded, result.Error);
        Assert.Contains("matroska", result.Container, StringComparison.Ordinal);
        Assert.InRange(result.Duration!.Value.TotalSeconds, 3.5, 4.5);
        var video = result.Streams.Single(s => s.Type == MediaStreamType.Video);
        Assert.Equal(("hevc", 160, 90, 10), (video.Codec, video.Width, video.Height, video.BitDepth));
        Assert.Equal(10, video.FrameRate);
        Assert.Equal("tur", result.Streams.Single(s => s.Type == MediaStreamType.Subtitle).Language);
    }

    [Fact]
    public async Task Truncated_file_is_a_failed_result_not_an_exception()
    {
        using var generator = SyntheticMediaGenerator.TryCreate();
        Assert.SkipWhen(generator is null, FfmpegTestEnvironment.SkipReason);
        var file = await generator.CreateTruncatedAsync(_directory.Path, "bozuk", Ct);

        var result = await CreateClient().ProbeAsync(file, Ct);

        Assert.False(result.Succeeded);
        Assert.Contains("moov atom not found", result.Error, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        _jobObject.Dispose();
        _directory.Dispose();
    }

    private FfprobeClient CreateClient()
    {
        var runner = new ProcessRunner(_jobObject);
        var environment = new FfmpegEnvironment(
            Options.Create(new FfmpegOptions { Directory = FfmpegTestEnvironment.Directory }),
            runner,
            NullLogger<FfmpegEnvironment>.Instance);
        return new FfprobeClient(environment, runner);
    }
}
