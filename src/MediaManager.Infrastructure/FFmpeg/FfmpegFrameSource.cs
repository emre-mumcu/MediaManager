using System.Globalization;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Artworks;
using MediaManager.Infrastructure.Imaging;
using MediaManager.Infrastructure.Processes;
using Microsoft.Extensions.Logging;

namespace MediaManager.Infrastructure.FFmpeg;

/// <summary>Cache dizinindeki geçici dosyada tutulan kare; atıldığında dosya silinir.</summary>
internal sealed class TemporaryVideoFrame(string filePath, TimeSpan time, FrameStatistics statistics) : IVideoFrame
{
    public string FilePath { get; } = filePath;

    public TimeSpan Time { get; } = time;

    public FrameStatistics Statistics { get; } = statistics;

    /// <summary>Virüs tarayıcısı gibi süreçler yeni yazılan dosyayı kısa süre kilitleyebilir; silme birkaç kez denenir.</summary>
    internal const int DeleteAttempts = 4;

    public void Dispose()
    {
        for (var attempt = 1; attempt <= DeleteAttempts; attempt++)
        {
            try
            {
                File.Delete(FilePath);
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Son denemede de silinemezse dosya kalır; uygulama başlangıcında TemporaryDirectoryJanitor temizler.
                Thread.Sleep(25 * attempt);
            }
        }
    }
}

/// <summary>
/// FFmpeg ile kare çıkarır (Architecture §6.5): <c>-ss</c> ile hızlı konumlanır, <c>thumbnail</c> filtresiyle
/// sonraki 50 kare içinden en temsilcisini seçer, en fazla 1920 px genişlikte 8-bit RGB PNG yazar.
/// Medya klasörüne yazılmaz; çıktı <c>{Cache}\tmp</c> altındadır.
/// </summary>
internal sealed class FfmpegFrameSource(
    FfmpegEnvironment environment,
    ProcessRunner runner,
    AppPaths paths,
    ILogger<FfmpegFrameSource> logger) : IVideoFrameSource
{
    internal const int ThumbnailWindowFrames = 50;
    internal const string TemporaryDirectoryName = "tmp";
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    public async Task<IVideoFrame?> CaptureAsync(string videoPath, int videoStreamIndex, TimeSpan time, CancellationToken cancellationToken)
    {
        var status = await environment.GetStatusAsync().WaitAsync(cancellationToken);
        if (!status.IsAvailable)
        {
            throw new InvalidOperationException("FFmpeg kullanılamıyor; kapak üretilemedi.");
        }

        var directory = Path.Combine(paths.Cache, TemporaryDirectoryName);
        Directory.CreateDirectory(directory);
        var output = Path.Combine(directory, $"{Guid.CreateVersion7():N}.png");

        string[] arguments =
        [
            "-hide_banner", "-nostdin", "-loglevel", "error", "-y",
            "-ss", time.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture),
            "-i", videoPath,
            "-map", $"0:{videoStreamIndex.ToString(CultureInfo.InvariantCulture)}",
            "-vf", $"thumbnail={ThumbnailWindowFrames.ToString(CultureInfo.InvariantCulture)},scale='min(1920,iw)':-2",
            "-frames:v", "1", "-pix_fmt", "rgb24", "-update", "1",
            output,
        ];

        var result = await runner.RunAsync(status.Paths!.Ffmpeg, arguments, Timeout, cancellationToken);
        if (!result.Succeeded || !File.Exists(output))
        {
            logger.LogDebug("Kare çıkarılamadı ({Time}): {Video}: {Error}", time, videoPath, result.StandardError);
            TryDelete(output);
            return null;
        }

        var statistics = SkiaFrameAnalyzer.Analyze(output);
        if (statistics is null)
        {
            TryDelete(output);
            return null;
        }

        return new TemporaryVideoFrame(output, time, statistics);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Yok sayılır.
        }
    }
}
