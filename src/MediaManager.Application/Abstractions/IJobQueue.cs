using MediaManager.Domain.Operations;

namespace MediaManager.Application.Abstractions;

/// <summary>Arka plan işlerini kuyruğa alır (ADR-0016).</summary>
public interface IJobQueue
{
    /// <summary>
    /// İşi kaydeder ve kuyruğa alır. Aynı tür ve hedef için kuyrukta veya çalışmakta olan bir iş varsa
    /// yeni iş oluşturulmaz, var olanın kimliği döner.
    /// </summary>
    Task<Guid> EnqueueAsync(JobKind kind, JobPriority priority, Guid? targetId, Guid? requestedByUserId, CancellationToken cancellationToken);
}
