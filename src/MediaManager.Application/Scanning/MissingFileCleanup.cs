using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
using MediaManager.Application.Media;
using MediaManager.Application.Metadata;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MediaManager.Application.Scanning;

/// <summary>Temizlik sonucu.</summary>
/// <param name="Files">Silinen dosya kayıtları.</param>
/// <param name="Items">Dosyası kalmadığı için silinen öğeler (izleme verisi ve ekstralarıyla).</param>
public sealed record MissingCleanupResult(int Files, int Items);

/// <summary>
/// Süresi dolan kayıp dosyaların temizliği (Database-Design §4): <see cref="ScanningOptions.MissingRetentionDays"/> günden uzun
/// süredir <see cref="MediaFileState.Missing"/> olan dosya kayıtları silinir. Bütün dosyaları silinen öğe de silinir; izleme
/// verisi ve ekstraları veritabanında cascade ile gider. Diskteki hiçbir dosyaya dokunulmaz. Çevrimdışı klasörlerin dosyaları
/// kayıp sayılmadığı için bu temizlikten etkilenmez.
/// </summary>
public sealed class MissingFileCleanup(
    IMediaDbContext db,
    IDbWriteGate writeGate,
    TimeProvider timeProvider,
    IOptionsMonitor<ScanningOptions> options,
    ILogger<MissingFileCleanup> logger)
{
    public async Task<MissingCleanupResult> RunAsync(CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow().UtcDateTime - options.CurrentValue.MissingRetention;
        var expired = await db.MediaFiles
            .Where(file => file.State == MediaFileState.Missing && file.MissingSince <= cutoff)
            .ToListAsync(cancellationToken);
        if (expired.Count == 0)
        {
            return new MissingCleanupResult(0, 0);
        }

        var itemIds = expired.Select(file => file.MediaItemId).Distinct().ToList();
        var orphans = await db.MediaItems
            .Where(item => itemIds.Contains(item.Id)
                && item.Files.All(file => file.State == MediaFileState.Missing && file.MissingSince <= cutoff))
            .ToListAsync(cancellationToken);

        db.MediaFiles.RemoveRange(expired);
        db.MediaItems.RemoveRange(orphans);
        await using (await writeGate.AcquireAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);

            // Bölümleri giden sezon ve diziler (İB 6.4a).
            if (await MediaHierarchy.RemoveEmptyContainersAsync(db, cancellationToken) > 0)
            {
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        logger.LogInformation("Süresi dolan kayıp dosyalar silindi: {Files} dosya, {Items} öğe", expired.Count, orphans.Count);
        return new MissingCleanupResult(expired.Count, orphans.Count);
    }
}

/// <summary>
/// Günlük bakım işi (<see cref="JobKind.Maintenance"/>): kayıp dosya temizliği, ardından boşta kalan tür/etiket/kişi/koleksiyon
/// kayıtları, yetim önbellek klasörleri ve <c>PRAGMA optimize</c> (İB 10.6).
/// </summary>
public sealed class MaintenanceJobHandler(
    MissingFileCleanup cleanup, OrphanMetadataCleanup metadataCleanup, Storage.IStorageMaintenance? storage = null) : IBackgroundJobHandler
{
    public JobKind Kind => JobKind.Maintenance;

    public async Task ExecuteAsync(BackgroundJob job, IJobProgress progress, CancellationToken cancellationToken)
    {
        var result = await cleanup.RunAsync(cancellationToken);
        await metadataCleanup.RunAsync(cancellationToken);
        if (storage is not null)
        {
            await storage.RemoveOrphanCacheAsync(cancellationToken);
            await storage.OptimizeDatabaseAsync(cancellationToken);
        }

        progress.Report(1, JobMessage.Of(JobMessageKind.MissingFilesRemoved, result.Files, result.Items));
    }
}
