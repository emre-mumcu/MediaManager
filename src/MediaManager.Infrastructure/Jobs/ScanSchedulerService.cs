using MediaManager.Application.Scanning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.Jobs;

/// <summary>
/// Zamanlanmış taramaları ve günlük bakım işini her <see cref="ScanScheduler.CheckInterval"/> sürede bir kuyruğa alır
/// (Architecture §6.2). Bir turdaki hata sonraki turları durdurmaz.
/// </summary>
internal sealed class ScanSchedulerService(
    IServiceScopeFactory scopes,
    IOptionsMonitor<ScanningOptions> options,
    TimeProvider timeProvider,
    ILogger<ScanSchedulerService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.CurrentValue.BackgroundEnabled)
        {
            logger.LogInformation("Zamanlanmış tarama ve bakım kapalı");
            return;
        }

        using var timer = new PeriodicTimer(ScanScheduler.CheckInterval, timeProvider);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<ScanScheduler>().EnqueueDueAsync(stoppingToken);
                if (result.ScannedLibraries.Count > 0)
                {
                    logger.LogInformation("Zamanlanmış tarama kuyruğa alındı: {Count} kütüphane", result.ScannedLibraries.Count);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Zamanlanmış tarama denetimi başarısız oldu");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
