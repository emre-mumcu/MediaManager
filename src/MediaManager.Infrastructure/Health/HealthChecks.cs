using MediaManager.Application.Abstractions;
using MediaManager.Infrastructure.FFmpeg;
using MediaManager.Infrastructure.Persistence;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MediaManager.Infrastructure.Health;

/// <summary>Veritabanına bağlanılabiliyor mu?</summary>
internal sealed class DatabaseHealthCheck(MediaDbContext context) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext healthContext, CancellationToken cancellationToken = default) =>
        await context.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Veritabanına bağlanılamıyor.");
}

/// <summary>FFmpeg bulundu mu ve sürümü destekleniyor mu?</summary>
internal sealed class FfmpegHealthCheck(FfmpegEnvironment ffmpeg) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var status = await ffmpeg.GetStatusAsync().WaitAsync(cancellationToken);
        if (!status.IsAvailable)
        {
            return HealthCheckResult.Unhealthy(status.Problem);
        }

        var data = new Dictionary<string, object>
        {
            ["version"] = status.VersionText ?? string.Empty,
            ["path"] = status.Paths!.Ffmpeg,
            ["minimumVersion"] = FfmpegVersion.Minimum.ToString(),
        };

        if (status.Version is null)
        {
            return HealthCheckResult.Degraded("FFmpeg sürümü doğrulanamadı (git derlemesi olabilir).", data: data);
        }

        return status.IsVersionSupported
            ? HealthCheckResult.Healthy(data: data)
            : HealthCheckResult.Degraded($"FFmpeg {FfmpegVersion.Minimum} veya üstü önerilir.", data: data);
    }
}

/// <summary>NVENC kullanılabilir mi? Değilse yazılım kodlamaya düşülür (ADR-0006).</summary>
internal sealed class NvencHealthCheck(FfmpegEnvironment ffmpeg) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var status = await ffmpeg.GetStatusAsync().WaitAsync(cancellationToken);
        if (status.NvencAvailable)
        {
            return HealthCheckResult.Healthy();
        }

        var data = status.NvencProblem is null
            ? null
            : new Dictionary<string, object> { ["reason"] = status.NvencProblem };

        return HealthCheckResult.Degraded("NVENC kullanılamıyor; transcoding yazılım encoder'ı (libx264) ile yapılır.", data: data);
    }
}

/// <summary>Veri ve transcoding dizinlerinin bulunduğu disklerde yeterli boş alan var mı?</summary>
internal sealed class DiskSpaceHealthCheck(AppPaths paths) : IHealthCheck
{
    internal const long Gigabyte = 1024L * 1024 * 1024;
    internal const long UnhealthyBelowBytes = 1 * Gigabyte;

    /// <summary>Transcoding oturumu başlatmak için gereken alan (Architecture §6.7).</summary>
    internal const long DegradedBelowBytes = 5 * Gigabyte;

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var data = new Dictionary<string, object>();
        var worst = HealthStatus.Healthy;

        foreach (var (name, directory) in new[] { ("data", paths.Data), ("transcoding", paths.Transcoding) })
        {
            var free = new DriveInfo(Path.GetPathRoot(directory)!).AvailableFreeSpace;
            data[$"{name}FreeGb"] = Math.Round((double)free / Gigabyte, 1);
            var status = Evaluate(free);
            if (status < worst)
            {
                worst = status;
            }
        }

        return Task.FromResult(new HealthCheckResult(
            worst,
            worst == HealthStatus.Healthy ? null : "Disk alanı azalıyor.",
            data: data));
    }

    internal static HealthStatus Evaluate(long freeBytes) => freeBytes switch
    {
        < UnhealthyBelowBytes => HealthStatus.Unhealthy,
        < DegradedBelowBytes => HealthStatus.Degraded,
        _ => HealthStatus.Healthy,
    };
}
