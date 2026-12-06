using MediaManager.Domain.Common;

namespace MediaManager.Domain.Operations;

/// <summary>İş türleri. Değerler veritabanında saklandığı için değiştirilmez.</summary>
public enum JobKind
{
    LibraryScan = 1,
    FolderScan = 2,
    ProbeBatch = 3,
    ArtworkBatch = 4,
    PhotoExifBatch = 5,
    Maintenance = 7,
    Backup = 8,
}

public enum JobStatus
{
    Queued = 1,
    Running = 2,
    Succeeded = 3,
    Failed = 4,
    Cancelled = 5,
    Interrupted = 6,
}

public enum JobPriority
{
    High = 1,
    Normal = 2,
    Low = 3,
}

/// <summary>
/// İzlenen bir arka plan işi (ADR-0016, Database-Design §3.7). Durum geçişleri burada zorlanır:
/// <code>
/// Queued ──Start──► Running ──Succeed──► Succeeded
///   ▲                 │ ├──Fail──────► Failed ──Retry (deneme hakkı varsa)──► Queued
///   │                 │ └──MarkInterrupted──► Interrupted ──Start──► Running
///   └── Cancel (Queued/Running/Interrupted) ──► Cancelled
/// </code>
/// </summary>
public sealed class BackgroundJob
{
    public const int DefaultMaxAttempts = 3;

    private BackgroundJob()
    {
    }

    public Guid Id { get; private set; }

    public JobKind Kind { get; private set; }

    public JobStatus Status { get; private set; }

    public JobPriority Priority { get; private set; }

    /// <summary>İşin hedefi (kütüphane, klasör vb.); türüne göre yorumlanır.</summary>
    public Guid? TargetId { get; private set; }

    public string? PayloadJson { get; private set; }

    public Guid? ParentJobId { get; private set; }

    /// <summary>0–1 arası ilerleme.</summary>
    public double Progress { get; private set; }

    public string? ProgressText { get; private set; }

    public int Attempt { get; private set; }

    public int MaxAttempts { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? StartedAt { get; private set; }

    public DateTime? CompletedAt { get; private set; }

    /// <summary>Kullanıcıya gösterilecek özet hata; ayrıntı loglardadır.</summary>
    public string? Error { get; private set; }

    public Guid? RequestedByUserId { get; private set; }

    public static BackgroundJob Create(
        JobKind kind,
        JobPriority priority,
        DateTime createdAtUtc,
        Guid? targetId = null,
        string? payloadJson = null,
        Guid? parentJobId = null,
        Guid? requestedByUserId = null,
        int maxAttempts = DefaultMaxAttempts)
    {
        if (maxAttempts < 1)
        {
            throw new DomainException("Bir işin en az bir deneme hakkı olmalıdır.");
        }

        return new BackgroundJob
        {
            Id = Guid.CreateVersion7(),
            Kind = kind,
            Priority = priority,
            Status = JobStatus.Queued,
            TargetId = targetId,
            PayloadJson = payloadJson,
            ParentJobId = parentJobId,
            RequestedByUserId = requestedByUserId,
            MaxAttempts = maxAttempts,
            CreatedAt = createdAtUtc,
        };
    }

    public bool CanRetry => Status == JobStatus.Failed && Attempt < MaxAttempts;

    public void Start(DateTime nowUtc)
    {
        EnsureStatus(nameof(Start), JobStatus.Queued, JobStatus.Interrupted);
        Status = JobStatus.Running;
        Attempt++;
        StartedAt = nowUtc;
        CompletedAt = null;
        Progress = 0;
        ProgressText = null;
        Error = null;
    }

    public void ReportProgress(double progress, string? text)
    {
        EnsureStatus(nameof(ReportProgress), JobStatus.Running);
        Progress = Math.Clamp(progress, 0, 1);
        ProgressText = text;
    }

    public void Succeed(DateTime nowUtc)
    {
        EnsureStatus(nameof(Succeed), JobStatus.Running);
        Status = JobStatus.Succeeded;
        Progress = 1;
        CompletedAt = nowUtc;
    }

    public void Fail(string error, DateTime nowUtc)
    {
        EnsureStatus(nameof(Fail), JobStatus.Running);
        Status = JobStatus.Failed;
        Error = error;
        CompletedAt = nowUtc;
    }

    public void Retry()
    {
        if (!CanRetry)
        {
            throw new DomainException($"İş yeniden denenemez (durum: {Status}, deneme: {Attempt}/{MaxAttempts}).");
        }

        Status = JobStatus.Queued;
        CompletedAt = null;
    }

    /// <summary>Yönetici isteğiyle yeniden kuyruğa alma (İB 9.5): başarısız veya iptal edilmiş iş, deneme sayacı sıfırlanarak yeniden başlar.</summary>
    public bool CanRequeue => Status is JobStatus.Failed or JobStatus.Cancelled;

    /// <summary>İptal edilebilir: kuyrukta, çalışıyor veya yarım kalmış.</summary>
    public bool CanCancel => Status is JobStatus.Queued or JobStatus.Running or JobStatus.Interrupted;

    public void Requeue()
    {
        EnsureStatus(nameof(Requeue), JobStatus.Failed, JobStatus.Cancelled);
        Status = JobStatus.Queued;
        Attempt = 0;
        Progress = 0;
        ProgressText = null;
        Error = null;
        StartedAt = null;
        CompletedAt = null;
    }

    public void Cancel(DateTime nowUtc)
    {
        EnsureStatus(nameof(Cancel), JobStatus.Queued, JobStatus.Running, JobStatus.Interrupted);
        Status = JobStatus.Cancelled;
        CompletedAt = nowUtc;
    }

    /// <summary>Uygulama yeniden başladığında yarım kalmış işler için kullanılır.</summary>
    public void MarkInterrupted()
    {
        EnsureStatus(nameof(MarkInterrupted), JobStatus.Running);
        Status = JobStatus.Interrupted;
    }

    private void EnsureStatus(string operation, params JobStatus[] allowed)
    {
        if (!allowed.Contains(Status))
        {
            throw new DomainException($"'{operation}' işlemi {Status} durumundaki bir iş için geçersiz.");
        }
    }
}
