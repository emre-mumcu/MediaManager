using Microsoft.Extensions.Hosting;

namespace MediaManager.Infrastructure.Streaming;

/// <summary>
/// HLS oturum temizliği (ADR-0019): başlangıçta önceki çalışmadan kalan dizinleri siler, sonra 15 saniyede bir heartbeat süresi dolan
/// oturumları kapatır. Uygulama kapanırken bütün oturumlar <see cref="HlsSessionManager.Dispose"/> ile kapanır.
/// </summary>
internal sealed class HlsSessionJanitor(HlsSessionManager sessions) : BackgroundService
{
    internal static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        sessions.DeleteLeftovers();
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            sessions.Sweep();
        }
    }
}
