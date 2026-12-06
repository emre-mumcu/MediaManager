using MediaManager.Application.Abstractions;
using MediaManager.Application.Playback;
using MediaManager.Application.Storage;
using MediaManager.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Infrastructure.Storage;

/// <inheritdoc cref="IStorageMaintenance"/>
internal sealed class StorageMaintenance(MediaDbContext context, AppPaths paths, ILogger<StorageMaintenance> logger) : IStorageMaintenance
{
    internal const string ArtworkFolder = "artwork";
    internal const string PhotosFolder = "photos";

    public Task<StorageUsage> MeasureAsync(string backupDirectory, CancellationToken cancellationToken) => Task.Run(() =>
    {
        var database = Path.Combine(paths.Data, SqliteDatabase.FileName);
        var artwork = Size(Path.Combine(paths.Cache, ArtworkFolder), cancellationToken);
        var photos = Size(Path.Combine(paths.Cache, PhotosFolder), cancellationToken);
        var subtitles = Size(Path.Combine(paths.Cache, SubtitleConversions.DirectoryName), cancellationToken);
        return new StorageUsage(
            FileSize(database) + FileSize(database + "-wal") + FileSize(database + "-shm"),
            artwork,
            photos,
            subtitles,
            Math.Max(0, Size(paths.Cache, cancellationToken) - artwork - photos - subtitles),
            Size(paths.Transcoding, cancellationToken),
            Size(paths.Uploads, cancellationToken),
            Size(backupDirectory, cancellationToken),
            Size(paths.Logs, cancellationToken),
            FreeSpace(paths.Root));
    }, cancellationToken);

    public async Task<CacheCleanupResult> RemoveOrphanCacheAsync(CancellationToken cancellationToken)
    {
        var items = (await context.MediaItems.AsNoTracking().Select(item => item.Id).ToListAsync(cancellationToken)).ToHashSet();
        var files = (await context.MediaFiles.AsNoTracking().Select(file => file.Id).ToListAsync(cancellationToken)).ToHashSet();
        var removed = 0;
        long freed = 0;
        foreach (var (folder, known) in new[] { (ArtworkFolder, items), (PhotosFolder, items) })
        {
            // Yapı: {klasör}\{son iki karakter}\{kimlik (N)}
            foreach (var bucket in Subdirectories(Path.Combine(paths.Cache, folder)))
            {
                foreach (var directory in Subdirectories(bucket))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (IsOrphan(directory, known))
                    {
                        (removed, freed) = (removed + 1, freed + Delete(directory, cancellationToken));
                    }
                }
            }
        }

        foreach (var directory in Subdirectories(Path.Combine(paths.Cache, SubtitleConversions.DirectoryName)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsOrphan(directory, files))
            {
                (removed, freed) = (removed + 1, freed + Delete(directory, cancellationToken));
            }
        }

        if (removed > 0)
        {
            logger.LogInformation("Yetim önbellek klasörleri silindi: {Folders} klasör, {Bytes} bayt", removed, freed);
        }

        return new CacheCleanupResult(removed, freed);
    }

    public async Task OptimizeDatabaseAsync(CancellationToken cancellationToken) =>
        await context.Database.ExecuteSqlRawAsync("PRAGMA optimize;", cancellationToken);

    /// <summary>Adı geçerli bir kimlik olan ve veritabanında karşılığı olmayan klasör. Tanınmayan adlara dokunulmaz.</summary>
    private static bool IsOrphan(string directory, HashSet<Guid> known) =>
        Guid.TryParseExact(Path.GetFileName(directory), "N", out var id) && !known.Contains(id);

    private static IEnumerable<string> Subdirectories(string directory) =>
        Directory.Exists(directory) ? Directory.EnumerateDirectories(directory).ToList() : [];

    private long Delete(string directory, CancellationToken cancellationToken)
    {
        var size = Size(directory, cancellationToken);
        try
        {
            Directory.Delete(directory, recursive: true);
            return size;
        }
        catch (IOException exception)
        {
            logger.LogWarning(exception, "Önbellek klasörü silinemedi: {Directory}", directory);
            return 0;
        }
    }

    private static long Size(string directory, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(directory))
        {
            return 0;
        }

        long total = 0;
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            total += file.Length;
        }

        return total;
    }

    private static long FileSize(string path) => File.Exists(path) ? new FileInfo(path).Length : 0;

    private static long? FreeSpace(string path)
    {
        try
        {
            return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
