using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Infrastructure.Jobs;

/// <inheritdoc cref="IJobControl"/>
internal sealed class JobControl(
    IMediaDbContext db,
    JobChannel channel,
    RunningJobs running,
    JobChangeNotifier notifier,
    TimeProvider timeProvider,
    ILogger<JobControl> logger) : IJobControl
{
    public async Task<bool> CancelAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await db.BackgroundJobs.SingleOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job is not { CanCancel: true })
        {
            return false;
        }

        if (job.Status == JobStatus.Running)
        {
            // İşçi iptali yakalayınca işi Cancelled yapar ve sinyal gönderir.
            logger.LogInformation("Çalışan iş iptal ediliyor: {Kind} {JobId}", job.Kind, job.Id);
            return running.Cancel(jobId);
        }

        job.Cancel(timeProvider.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Bekleyen iş iptal edildi: {Kind} {JobId}", job.Kind, job.Id);
        notifier.Notify(jobId);
        return true;
    }

    public async Task<bool> RetryAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await db.BackgroundJobs.SingleOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job is not { CanRequeue: true })
        {
            return false;
        }

        job.Requeue();
        await db.SaveChangesAsync(cancellationToken);
        channel.Publish(jobId);
        logger.LogInformation("İş elle yeniden kuyruğa alındı: {Kind} {JobId}", job.Kind, job.Id);
        notifier.Notify(jobId);
        return true;
    }
}
