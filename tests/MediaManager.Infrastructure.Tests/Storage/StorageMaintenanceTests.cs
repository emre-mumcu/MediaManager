using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Infrastructure.Storage;
using MediaManager.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Infrastructure.Tests.Storage;

/// <summary>Depolama (İB 10.6): yalnızca karşılığı olmayan önbellek klasörleri silinir; alan ölçümü; veritabanı iyileştirme.</summary>
public sealed class StorageMaintenanceTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Orphan_cache_folders_are_removed_and_usage_is_measured()
    {
        using var database = await TestDatabase.CreateAsync();
        Guid itemId, fileId;
        await using (var context = database.CreateContext())
        {
            var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
            var folder = library.AddFolder(@"D:\Filmler", Now);
            var movie = new Movie(library.Id, "Film", 2020, Now);
            var file = movie.AddFile(folder.Id, "Film.mkv", 1_000, Now);
            context.MediaLibraries.Add(library);
            context.MediaItems.Add(movie);
            await context.SaveChangesAsync(Ct);
            (itemId, fileId) = (movie.Id, file.Id);
        }

        var cache = database.Paths.Cache;
        var kept = await WriteAsync(cache, "artwork", itemId);
        var keptPhoto = await WriteAsync(cache, "photos", itemId);
        var orphan = await WriteAsync(cache, "artwork", Guid.NewGuid());
        var orphanPhoto = await WriteAsync(cache, "photos", Guid.NewGuid());
        var keptSubtitles = Directory.CreateDirectory(Path.Combine(cache, "subtitles", fileId.ToString("N"))).FullName;
        await File.WriteAllTextAsync(Path.Combine(keptSubtitles, "e2-1.vtt"), "WEBVTT", Ct);
        var orphanSubtitles = Directory.CreateDirectory(Path.Combine(cache, "subtitles", Guid.NewGuid().ToString("N"))).FullName;
        await File.WriteAllTextAsync(Path.Combine(orphanSubtitles, "e2-1.vtt"), "WEBVTT", Ct);
        var unknown = Directory.CreateDirectory(Path.Combine(cache, "artwork", "zz", "elle-eklenen")).FullName;

        await using var check = database.CreateContext();
        var storage = new StorageMaintenance(check, database.Paths, NullLogger<StorageMaintenance>.Instance);
        var before = await storage.MeasureAsync(database.Paths.Backups, Ct);
        Assert.Equal(8, before.ArtworkCacheBytes);
        Assert.Equal(8, before.PhotoCacheBytes);
        Assert.Equal(12, before.SubtitleCacheBytes);
        Assert.True(before.DatabaseBytes > 0);

        var result = await storage.RemoveOrphanCacheAsync(Ct);

        Assert.Equal((3, 4L + 4 + 6), (result.RemovedFolders, result.FreedBytes));
        Assert.True(Directory.Exists(kept) && Directory.Exists(keptPhoto) && Directory.Exists(keptSubtitles) && Directory.Exists(unknown));
        Assert.False(Directory.Exists(orphan) || Directory.Exists(orphanPhoto) || Directory.Exists(orphanSubtitles));
        await storage.OptimizeDatabaseAsync(Ct);
    }

    private static async Task<string> WriteAsync(string cache, string folder, Guid id)
    {
        var name = id.ToString("N");
        var directory = Directory.CreateDirectory(Path.Combine(cache, folder, name[^2..], name)).FullName;
        await File.WriteAllTextAsync(Path.Combine(directory, "a.webp"), "webp", Ct);
        return directory;
    }
}
