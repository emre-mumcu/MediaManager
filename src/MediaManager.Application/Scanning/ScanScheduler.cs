using MediaManager.Application.Abstractions;
using MediaManager.Application.Libraries;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Scanning;

/// <summary>Bir zamanlayıcı turunun sonucu.</summary>
/// <param name="ScannedLibraries">Taraması kuyruğa alınan kütüphaneler.</param>
/// <param name="MaintenanceQueued">Bakım işi kuyruğa alındı mı.</param>
public sealed record ScheduleResult(IReadOnlyList<Guid> ScannedLibraries, bool MaintenanceQueued);

/// <summary>
/// Zamanlanmış tarama ve günlük bakım (P0 §6 "Zamanlanmış tarama", Architecture §6.2). Arka plan servisi her
/// <see cref="CheckInterval"/> sürede bir <see cref="EnqueueDueAsync"/> çağırır.
/// <list type="bullet">
/// <item>Bir kütüphane, son taraması (veya son tarama işi; başarısız olsa bile) aralığından daha eskiyse ve en az bir klasörü
/// çevrimiçiyse taranır. Başarısız tarama her turda yeniden denenmez; bir sonraki aralığı bekler.</item>
/// <item>Aralığı 0 olan, devre dışı veya taranamayan türdeki kütüphaneler atlanır.</item>
/// <item>Bakım işi (kayıp dosya temizliği) günde bir kez kuyruğa alınır.</item>
/// </list>
/// </summary>
public sealed class ScanScheduler(IMediaDbContext db, IJobQueue queue, TimeProvider timeProvider)
{
    public static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(1);

    public static readonly TimeSpan MaintenanceInterval = TimeSpan.FromDays(1);

    public async Task<ScheduleResult> EnqueueDueAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var kinds = LibraryService.SupportedKinds.ToList();
        var candidates = await db.MediaLibraries.AsNoTracking()
            .Where(library => library.IsEnabled && library.ScanIntervalMinutes > 0 && kinds.Contains(library.Kind))
            .Where(library => library.Folders.Any(folder => folder.Status == SourceStatus.Online))
            .Select(library => new
            {
                library.Id,
                library.ScanIntervalMinutes,
                library.LastScanAt,
                LastJobAt = db.BackgroundJobs
                    .Where(job => job.Kind == JobKind.LibraryScan && job.TargetId == library.Id)
                    .Max(job => (DateTime?)job.CreatedAt),
            })
            .ToListAsync(cancellationToken);

        var due = new List<Guid>();
        foreach (var library in candidates)
        {
            var lastActivity = Max(library.LastScanAt, library.LastJobAt);
            if (lastActivity is null || lastActivity.Value.AddMinutes(library.ScanIntervalMinutes) <= now)
            {
                await queue.EnqueueAsync(JobKind.LibraryScan, JobPriority.Low, library.Id, requestedByUserId: null, cancellationToken);
                due.Add(library.Id);
            }
        }

        var lastMaintenance = await db.BackgroundJobs.Where(job => job.Kind == JobKind.Maintenance).MaxAsync(job => (DateTime?)job.CreatedAt, cancellationToken);
        var maintenance = lastMaintenance is null || lastMaintenance.Value + MaintenanceInterval <= now;
        if (maintenance)
        {
            await queue.EnqueueAsync(JobKind.Maintenance, JobPriority.Low, targetId: null, requestedByUserId: null, cancellationToken);
        }

        return new ScheduleResult(due, maintenance);
    }

    private static DateTime? Max(DateTime? a, DateTime? b) => a is null ? b : b is null ? a : a > b ? a : b;
}
