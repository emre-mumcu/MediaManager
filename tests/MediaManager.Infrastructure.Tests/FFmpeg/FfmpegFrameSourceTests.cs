using MediaManager.Application.Abstractions;
using MediaManager.Application.Artworks;
using MediaManager.Domain.Media;
using MediaManager.Infrastructure.FFmpeg;
using MediaManager.Infrastructure.Processes;
using MediaManager.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.Tests.FFmpeg;

/// <summary>Gerçek FFmpeg ile kare çıkarma ve siyah kare tespiti (P0 §6). FFmpeg yoksa atlanır.</summary>
public sealed class FfmpegFrameSourceTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new("mm-frames-");
    private readonly WindowsJobObject _jobObject = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Frame_at_one_minute_of_black_intro_is_rejected_and_later_frame_is_usable()
    {
        using var generator = SyntheticMediaGenerator.TryCreate();
        Assert.SkipWhen(generator is null, FfmpegTestEnvironment.SkipReason);

        // İlk 75 sn siyah: 1. dakikadaki kare reddedilmeli, 90. saniyedeki kare kullanılabilir olmalı.
        var video = await generator.CreateAsync(SyntheticProfile.BlackFirstHalf, _directory.Path, "siyah girişli film (2026)", TimeSpan.FromSeconds(150), Ct);
        var source = CreateSource();

        using var atOneMinute = await source.CaptureAsync(video, 0, TimeSpan.FromSeconds(60), HdrFormat.None, Ct);
        using var atNinety = await source.CaptureAsync(video, 0, TimeSpan.FromSeconds(90), HdrFormat.None, Ct);

        Assert.NotNull(atOneMinute);
        Assert.False(FrameSelectionPolicy.IsUsable(atOneMinute.Statistics), $"Siyah kare kabul edildi: {atOneMinute.Statistics}");
        Assert.NotNull(atNinety);
        Assert.True(FrameSelectionPolicy.IsUsable(atNinety.Statistics), $"Renkli kare reddedildi: {atNinety.Statistics}");
    }

    [Fact]
    public async Task Temporary_frame_file_is_removed_on_dispose()
    {
        using var generator = SyntheticMediaGenerator.TryCreate();
        Assert.SkipWhen(generator is null, FfmpegTestEnvironment.SkipReason);
        var video = await generator.CreateAsync(SyntheticProfile.Mp4H264Aac, _directory.Path, "kısa", TimeSpan.FromSeconds(5), Ct);
        var paths = Paths();

        var frame = await CreateSource(paths).CaptureAsync(video, 0, TimeSpan.FromSeconds(1), HdrFormat.None, Ct);
        var file = Assert.IsType<TemporaryVideoFrame>(frame).FilePath;
        Assert.True(File.Exists(file));
        Assert.StartsWith(paths.Cache, file, StringComparison.OrdinalIgnoreCase);

        frame.Dispose();

        Assert.False(File.Exists(file));
    }

    /// <summary>İB 6.6a: HDR10 kare tone mapping ile alınır (zscale zinciri gerçek FFmpeg'de çalışır).</summary>
    [Fact]
    public async Task Hdr10_frame_is_tone_mapped()
    {
        using var generator = SyntheticMediaGenerator.TryCreate();
        Assert.SkipWhen(generator is null, FfmpegTestEnvironment.SkipReason);
        var video = await generator.CreateAsync(SyntheticProfile.Hdr10, _directory.Path, "hdr", TimeSpan.FromSeconds(3), Ct);

        using var frame = await CreateSource().CaptureAsync(video, 0, TimeSpan.FromSeconds(1), HdrFormat.Hdr10, Ct);

        Assert.NotNull(frame);
        Assert.True(FrameSelectionPolicy.IsUsable(frame.Statistics), $"Tone mapping sonrası kare kullanılamaz: {frame.Statistics}");
    }

    [Fact]
    public async Task Embedded_cover_is_extracted()
    {
        using var generator = SyntheticMediaGenerator.TryCreate();
        Assert.SkipWhen(generator is null, FfmpegTestEnvironment.SkipReason);
        var video = await generator.CreateAsync(SyntheticProfile.Mp4WithCover, _directory.Path, "kapakli", TimeSpan.FromSeconds(3), Ct);

        using var cover = await CreateSource().ExtractAttachedPictureAsync(video, 1, Ct);

        Assert.NotNull(cover);
        Assert.True(cover.Statistics.MeanLuma > 20);
    }

    [Fact]
    public async Task Broken_file_yields_no_frame()
    {
        using var generator = SyntheticMediaGenerator.TryCreate();
        Assert.SkipWhen(generator is null, FfmpegTestEnvironment.SkipReason);
        var broken = await generator.CreateTruncatedAsync(_directory.Path, "bozuk", Ct);

        Assert.Null(await CreateSource().CaptureAsync(broken, 0, TimeSpan.FromSeconds(1), HdrFormat.None, Ct));
    }

    public void Dispose()
    {
        _jobObject.Dispose();
        _directory.Dispose();
    }

    private AppPaths Paths()
    {
        var cache = _directory.Combine("Cache");
        return new AppPaths(_directory.Path, _directory.Path, cache, _directory.Path, _directory.Path, _directory.Path, _directory.Path);
    }

    private FfmpegFrameSource CreateSource(AppPaths? paths = null)
    {
        var runner = new ProcessRunner(_jobObject);
        var environment = new FfmpegEnvironment(
            Options.Create(new FfmpegOptions { Directory = FfmpegTestEnvironment.Directory }),
            runner,
            NullLogger<FfmpegEnvironment>.Instance);
        return new FfmpegFrameSource(environment, runner, paths ?? Paths(), NullLogger<FfmpegFrameSource>.Instance);
    }
}
