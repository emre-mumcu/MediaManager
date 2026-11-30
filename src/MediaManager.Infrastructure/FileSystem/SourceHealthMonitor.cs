using MediaManager.Application.Libraries;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.FileSystem;

/// <summary><c>MediaManager:Sources</c> yapılandırma bölümü.</summary>
public sealed class SourceMonitorOptions
{
    public const string SectionName = "MediaManager:Sources";

    /// <summary>
    /// Kaynak sağlık izleme açık mı. Varsayılan açık; bellekte çalışan test sunucusu, sahte kütüphane yollarını gerçek diskte
    /// yoklamasın diye kapatır.
    /// </summary>
    public bool MonitorEnabled { get; set; } = true;
}

/// <summary>
/// Medya kaynaklarını açılışta ve sonra her <see cref="SourceHealthService.CheckInterval"/> sürede bir denetler
/// (Architecture §6.2). Bir turdaki hata sonraki turları durdurmaz.
/// </summary>
internal sealed class SourceHealthMonitor(
    IServiceScopeFactory scopes,
    IOptions<SourceMonitorOptions> options,
    TimeProvider timeProvider,
    ILogger<SourceHealthMonitor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.MonitorEnabled)
        {
            logger.LogInformation("Medya kaynağı sağlık izleme kapalı");
            return;
        }

        using var timer = new PeriodicTimer(SourceHealthService.CheckInterval, timeProvider);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<SourceHealthService>().CheckAllAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Medya kaynağı sağlık denetimi başarısız oldu");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
