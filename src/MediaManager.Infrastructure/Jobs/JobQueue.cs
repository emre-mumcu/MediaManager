using System.Threading.Channels;
using MediaManager.Application.Abstractions;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Infrastructure.Jobs;

/// <summary>Bellekteki iş kanalı (singleton). Kalıcılık BackgroundJob tablosundadır (ADR-0016).</summary>
internal sealed class JobChannel
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });

    public ChannelReader<Guid> Reader => _channel.Reader;

    public void Publish(Guid jobId) => _channel.Writer.TryWrite(jobId);
}

/// <summary>İşi veritabanına kaydedip kanala yazar; aynı tür ve hedef için aktif iş varsa onu döndürür.</summary>
internal sealed class JobQueue(IMediaDbContext db, JobChannel channel, TimeProvider timeProvider) : IJobQueue
{
    public async Task<Guid> EnqueueAsync(JobKind kind, JobPriority priority, Guid? targetId, Guid? requestedByUserId, CancellationToken cancellationToken)
    {
        var active = await db.BackgroundJobs
            .Where(job => job.Kind == kind && job.TargetId == targetId
                && (job.Status == JobStatus.Queued || job.Status == JobStatus.Running))
            .Select(job => (Guid?)job.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (active is { } existing)
        {
            return existing;
        }

        var created = BackgroundJob.Create(kind, priority, timeProvider.GetUtcNow().UtcDateTime, targetId, requestedByUserId: requestedByUserId);
        db.BackgroundJobs.Add(created);
        await db.SaveChangesAsync(cancellationToken);

        channel.Publish(created.Id);
        return created.Id;
    }
}
