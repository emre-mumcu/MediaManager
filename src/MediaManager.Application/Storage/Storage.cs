using MediaManager.Application.Abstractions;
using MediaManager.Application.Backup;
using MediaManager.Domain.Operations;

namespace MediaManager.Application.Storage;

/// <summary>Depolama alanlarının kapladığı yer (bayt).</summary>
public sealed record StorageUsage(
    long DatabaseBytes,
    long ArtworkCacheBytes,
    long PhotoCacheBytes,
    long SubtitleCacheBytes,
    long OtherCacheBytes,
    long TranscodingBytes,
    long UploadsBytes,
    long BackupsBytes,
    long LogsBytes,
    long? FreeDiskBytes)
{
    public long CacheBytes => ArtworkCacheBytes + PhotoCacheBytes + SubtitleCacheBytes + OtherCacheBytes;
}

/// <summary>Önbellek temizliği sonucu.</summary>
public sealed record CacheCleanupResult(int RemovedFolders, long FreedBytes);

/// <summary>
/// Depolama ölçümü ve bakım (Infrastructure, İB 10.6): veri dizinindeki alanların boyutu; artık veritabanında karşılığı olmayan öğe ve dosyaların
/// önbellek klasörlerinin silinmesi; SQLite <c>PRAGMA optimize</c>. Önbellek yeniden üretilebilir; medya klasörlerine dokunulmaz.
/// </summary>
public interface IStorageMaintenance
{
    Task<StorageUsage> MeasureAsync(string backupDirectory, CancellationToken cancellationToken);

    Task<CacheCleanupResult> RemoveOrphanCacheAsync(CancellationToken cancellationToken);

    Task OptimizeDatabaseAsync(CancellationToken cancellationToken);
}

/// <summary>Depolama ekranı (yalnızca SuperAdmin/Admin sayfasından çağrılır). Temizlik, günlük bakım işiyle aynı yoldan arka planda çalışır.</summary>
public sealed class StorageService(IStorageMaintenance storage, BackupService backups, IJobQueue queue, ICurrentUser currentUser)
{
    public Task<StorageUsage> MeasureAsync(CancellationToken cancellationToken) => storage.MeasureAsync(backups.Directory, cancellationToken);

    /// <summary>Bakım işini (kayıp dosyalar, boşta kalan metadata, yetim önbellek, veritabanı iyileştirme) hemen kuyruğa alır.</summary>
    public Task<Guid> RequestMaintenanceAsync(CancellationToken cancellationToken) =>
        queue.EnqueueAsync(JobKind.Maintenance, JobPriority.Normal, targetId: null, currentUser.UserId, cancellationToken);
}
