using Microsoft.Extensions.Hosting;

namespace MediaManager.Infrastructure.FFmpeg;

/// <summary>
/// FFmpeg tespitini uygulama açılışında arka planda başlatır; böylece sonuç loglara erken düşer ve
/// ilk sağlık kontrolü beklemez. Uygulamanın açılmasını engellemez.
/// </summary>
internal sealed class FfmpegStartupProbe(FfmpegEnvironment ffmpeg) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => ffmpeg.GetStatusAsync().WaitAsync(stoppingToken);
}
