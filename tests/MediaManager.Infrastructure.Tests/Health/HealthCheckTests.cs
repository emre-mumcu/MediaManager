using MediaManager.Infrastructure.FFmpeg;
using MediaManager.Infrastructure.Health;
using MediaManager.Infrastructure.Processes;
using MediaManager.Testing;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.Tests.Health;

public sealed class HealthCheckTests
{
    private const long Gb = DiskSpaceHealthCheck.Gigabyte;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(0, HealthStatus.Unhealthy)]
    [InlineData(Gb - 1, HealthStatus.Unhealthy)]
    [InlineData(Gb, HealthStatus.Degraded)]
    [InlineData((5 * Gb) - 1, HealthStatus.Degraded)]
    [InlineData(5 * Gb, HealthStatus.Healthy)]
    public void Disk_space_thresholds(long freeBytes, HealthStatus expected) =>
        Assert.Equal(expected, DiskSpaceHealthCheck.Evaluate(freeBytes));

    [Fact]
    public async Task Disk_check_reports_free_space_for_data_and_transcoding()
    {
        using var database = await TestDatabase.CreateAsync(migrate: false);

        var result = await new DiskSpaceHealthCheck(database.Paths).CheckHealthAsync(new HealthCheckContext(), Ct);

        Assert.Contains("dataFreeGb", result.Data.Keys);
        Assert.Contains("transcodingFreeGb", result.Data.Keys);
    }

    [Fact]
    public async Task Database_check_is_healthy_for_reachable_database()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();

        var result = await new DatabaseHealthCheck(context).CheckHealthAsync(new HealthCheckContext(), Ct);

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task Missing_ffmpeg_is_unhealthy_and_nvenc_degraded()
    {
        using var empty = new TemporaryDirectory();
        using var job = new WindowsJobObject();
        var environment = new FfmpegEnvironment(
            Options.Create(new FfmpegOptions { Directory = empty.Path }),
            new ProcessRunner(job),
            NullLogger<FfmpegEnvironment>.Instance);

        var ffmpeg = await new FfmpegHealthCheck(environment).CheckHealthAsync(new HealthCheckContext(), Ct);
        var nvenc = await new NvencHealthCheck(environment).CheckHealthAsync(new HealthCheckContext(), Ct);

        Assert.Equal(HealthStatus.Unhealthy, ffmpeg.Status);
        Assert.Equal(HealthStatus.Degraded, nvenc.Status);
    }
}
