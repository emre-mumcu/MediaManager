using MediaManager.Application.Abstractions;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Jobs;

/// <summary>İş listesi filtresi.</summary>
public enum JobFilter
{
    All,

    /// <summary>Kuyrukta, çalışan veya yarım kalmış.</summary>
    Active,

    /// <summary>Başarısız, iptal edilmiş veya yarım kalmış.</summary>
    Problems,
}

/// <summary>Arka plan işleri ekranındaki satır. <paramref name="TargetName"/> hedef kütüphanenin adıdır (biliniyorsa).</summary>
public sealed record JobRow(
    Guid Id, JobKind Kind, JobStatus Status, string? TargetName, double Progress, JobMessage? Message, string? Error,
    int Attempt, int MaxAttempts, DateTime CreatedAt, DateTime? StartedAt, DateTime? CompletedAt, bool CanCancel, bool CanRetry);

/// <summary>
/// Arka plan işleri ekranı (İB 9.5): son işler, önce çalışan ve bekleyenler. Yalnızca yöneticilere açılan sayfadan çağrılır
/// (sayfa yetkilendirme politikası); iş kayıtları kullanıcıya özel değildir.
/// </summary>
public sealed class JobsService(IMediaDbContext db)
{
    internal const int ListSize = 100;

    public async Task<IReadOnlyList<JobRow>> ListAsync(JobFilter filter, CancellationToken cancellationToken)
    {
        var jobs = db.BackgroundJobs.AsNoTracking();
        jobs = filter switch
        {
            JobFilter.Active => jobs.Where(j => j.Status == JobStatus.Queued || j.Status == JobStatus.Running || j.Status == JobStatus.Interrupted),
            JobFilter.Problems => jobs.Where(j => j.Status == JobStatus.Failed || j.Status == JobStatus.Cancelled || j.Status == JobStatus.Interrupted),
            _ => jobs,
        };

        var rows = await jobs
            .OrderBy(j => j.Status == JobStatus.Running ? 0 : j.Status == JobStatus.Queued || j.Status == JobStatus.Interrupted ? 1 : 2)
            .ThenByDescending(j => j.CreatedAt)
            .Take(ListSize)
            .Select(j => new
            {
                Job = j,
                Library = db.MediaLibraries.Where(l => l.Id == j.TargetId).Select(l => l.Name).FirstOrDefault()
                    ?? db.LibraryFolders.Where(f => f.Id == j.TargetId)
                        .Join(db.MediaLibraries, f => f.LibraryId, l => l.Id, (f, l) => l.Name).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        return rows.Select(r => new JobRow(
                r.Job.Id, r.Job.Kind, r.Job.Status, r.Library, r.Job.Progress, JobMessage.Parse(r.Job.ProgressText), r.Job.Error,
                r.Job.Attempt, r.Job.MaxAttempts, r.Job.CreatedAt, r.Job.StartedAt, r.Job.CompletedAt, r.Job.CanCancel, r.Job.CanRequeue))
            .ToList();
    }
}
