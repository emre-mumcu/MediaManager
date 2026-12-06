using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Administration;

/// <summary>İçerik sayıları (sezon ve ekstralar hariç ana içerikler; bölümler ayrı).</summary>
public sealed record ContentCounts(int Movies, int Series, int Episodes, int Videos, int Photos, int Files, long TotalBytes);

/// <summary>Erişilemeyen kaynak klasör.</summary>
public sealed record SourceProblem(Guid LibraryId, string LibraryName, string Path, SourceStatus Status, DateTime? CheckedAt);

/// <summary>Yönetim paneli özeti (İB 10.1).</summary>
public sealed record DashboardSummary(
    int Libraries, int Folders, int Users, ContentCounts Content, IReadOnlyList<SourceProblem> SourceProblems, IReadOnlyList<JobRow> RecentJobs,
    int FailedJobs);

/// <summary>
/// Yönetim paneli (İB 10.1). Yalnızca SuperAdmin/Admin sayfasından çağrılır; sayılar bütün kütüphaneleri kapsar (yönetici görünümü).
/// </summary>
public sealed class DashboardService(IMediaDbContext db, IUserAccounts accounts, JobsService jobs)
{
    internal const int RecentJobCount = 6;

    public async Task<DashboardSummary> GetAsync(CancellationToken cancellationToken)
    {
        var kinds = await db.MediaItems.AsNoTracking()
            .Where(item => item.ParentId == null || item.Kind == MediaItemKind.Episode)
            .GroupBy(item => item.Kind)
            .Select(group => new { Kind = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Kind, row => row.Count, cancellationToken);
        var files = await db.MediaFiles.AsNoTracking()
            .GroupBy(_ => 1)
            .Select(group => new { Count = group.Count(), Bytes = group.Sum(file => file.SizeBytes) })
            .SingleOrDefaultAsync(cancellationToken);
        var content = new ContentCounts(
            kinds.GetValueOrDefault(MediaItemKind.Movie), kinds.GetValueOrDefault(MediaItemKind.Series), kinds.GetValueOrDefault(MediaItemKind.Episode),
            kinds.GetValueOrDefault(MediaItemKind.Video), kinds.GetValueOrDefault(MediaItemKind.Photo), files?.Count ?? 0, files?.Bytes ?? 0);

        var problems = await (
                from folder in db.LibraryFolders.AsNoTracking()
                join library in db.MediaLibraries.AsNoTracking() on folder.LibraryId equals library.Id
                where folder.Status == SourceStatus.Offline || folder.Status == SourceStatus.AccessDenied
                orderby library.Name
                select new SourceProblem(library.Id, library.Name, folder.Path, folder.Status, folder.LastCheckedAt))
            .ToListAsync(cancellationToken);

        var recent = await jobs.ListAsync(JobFilter.All, cancellationToken);
        var failed = await db.BackgroundJobs.CountAsync(job => job.Status == Domain.Operations.JobStatus.Failed, cancellationToken);

        return new DashboardSummary(
            await db.MediaLibraries.CountAsync(cancellationToken),
            await db.LibraryFolders.CountAsync(cancellationToken),
            (await accounts.ListAsync(cancellationToken)).Count,
            content,
            problems,
            recent.Take(RecentJobCount).ToList(),
            failed);
    }
}
