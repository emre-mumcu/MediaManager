using MediaManager.Application.Abstractions;
using MediaManager.Infrastructure.FFmpeg;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MediaManager.Infrastructure.FileSystem;

/// <summary>
/// Uygulama başlarken geçici dizinlerde kalan dosyaları siler (önceki çalışmada silinememiş kare dosyaları vb.).
/// Yalnızca uygulamanın kendi cache dizinine dokunur; medya klasörlerine asla dokunmaz (CLAUDE.md §5).
/// Transcoding geçici dizininin temizliği Phase 7'de (ADR-0019) buraya eklenir.
/// </summary>
internal sealed class TemporaryDirectoryJanitor(AppPaths paths, ILogger<TemporaryDirectoryJanitor> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var directory = TemporaryFramesDirectory(paths);
        if (!Directory.Exists(directory))
        {
            return Task.CompletedTask;
        }

        var deleted = 0;
        foreach (var file in Directory.EnumerateFiles(directory))
        {
            try
            {
                File.Delete(file);
                deleted++;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogDebug("Geçici dosya silinemedi: {File}", file);
            }
        }

        if (deleted > 0)
        {
            logger.LogInformation("{Count} geçici dosya temizlendi: {Directory}", deleted, directory);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    internal static string TemporaryFramesDirectory(AppPaths paths) =>
        Path.Combine(paths.Cache, FfmpegFrameSource.TemporaryDirectoryName);
}
