using MediaManager.Infrastructure.FFmpeg;
using MediaManager.Infrastructure.Processes;
using MediaManager.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.Tests.FFmpeg;

/// <summary>Gerçek FFmpeg ile entegrasyon testi; FFmpeg yoksa atlanır.</summary>
public sealed class FfmpegEnvironmentTests : IDisposable
{
    private readonly WindowsJobObject _jobObject = new();

    [Fact]
    public async Task Installed_ffmpeg_is_detected_with_supported_version()
    {
        Assert.SkipUnless(FfmpegTestEnvironment.IsAvailable, FfmpegTestEnvironment.SkipReason);

        var status = await CreateEnvironment(FfmpegTestEnvironment.Directory).GetStatusAsync();

        Assert.True(status.IsAvailable, status.Problem);
        Assert.NotNull(status.VersionText);
        Assert.True(status.IsVersionSupported, $"FFmpeg {status.VersionText} desteklenen en düşük sürümün altında.");
        TestContext.Current.SendDiagnosticMessage($"FFmpeg {status.VersionText}, NVENC: {status.NvencAvailable}");
    }

    [Fact]
    public async Task Missing_ffmpeg_is_reported_without_throwing()
    {
        using var empty = new TemporaryDirectory();

        var status = await CreateEnvironment(empty.Path).GetStatusAsync();

        Assert.False(status.IsAvailable);
        Assert.False(status.NvencAvailable);
        Assert.Contains("bulunamadı", status.Problem, StringComparison.Ordinal);
    }

    public void Dispose() => _jobObject.Dispose();

    private FfmpegEnvironment CreateEnvironment(string? directory) =>
        new(
            Options.Create(new FfmpegOptions { Directory = directory }),
            new ProcessRunner(_jobObject),
            NullLogger<FfmpegEnvironment>.Instance);
}
