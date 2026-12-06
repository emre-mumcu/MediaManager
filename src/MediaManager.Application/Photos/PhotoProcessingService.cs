using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
using MediaManager.Application.Scanning;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Common;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Photos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Application.Photos;

/// <summary>
/// Fotoğraf hattı (Architecture §6.6, İB 8.1–8.2): işlenmemiş (<see cref="MediaFile.ProbedAt"/> boş) fotoğrafların EXIF'i okunur,
/// <see cref="PhotoMetadata"/> ve zaman çizelgesi tarihi yazılır, ızgara görseli (<see cref="ArtworkType.Thumb"/>,
/// <see cref="ArtworkSource.PhotoFile"/>) üretilir. Görüntüleyici görseli ilk açılışta üretilir (ADR-0020 güncellemesi).
/// Desteklenmeyen biçimler (HEIC, RAW) işaretlenir; hata üretmez. Bekleyen iş veriden türetilir (ADR-0016).
/// </summary>
public sealed class PhotoProcessingService(
    IMediaDbContext db,
    IPhotoImaging imaging,
    IDbWriteGate writeGate,
    TimeProvider timeProvider,
    ILogger<PhotoProcessingService> logger)
{
    internal const int ChunkSize = 64;
    internal const int MaxParallel = 4;

    private sealed record Outcome(PhotoInfo? Info, RenderedPhoto? Grid, string Format, bool IsSupported, string? Error);

    /// <returns>İşlenen fotoğraf sayısı.</returns>
    public async Task<int> ProcessPendingAsync(Guid libraryId, IJobProgress progress, CancellationToken cancellationToken)
    {
        var pending = await (
                from file in db.MediaFiles
                join folder in db.LibraryFolders on file.LibraryFolderId equals folder.Id
                join item in db.MediaItems on file.MediaItemId equals item.Id
                where item.Kind == MediaItemKind.Photo && folder.LibraryId == libraryId && folder.Status == SourceStatus.Online
                    && file.State == MediaFileState.Present && file.ProbedAt == null
                orderby file.Id
                select new { File = file, Folder = folder, Item = item })
            .ToListAsync(cancellationToken);

        var processed = 0;
        foreach (var chunk in pending.Chunk(ChunkSize))
        {
            var outcomes = new Outcome[chunk.Length];
            await Parallel.ForEachAsync(
                Enumerable.Range(0, chunk.Length),
                new ParallelOptions { MaxDegreeOfParallelism = MaxParallel, CancellationToken = cancellationToken },
                (index, token) =>
                {
                    var entry = chunk[index];
                    outcomes[index] = Process(entry.Folder, entry.File, entry.Item.Id, token);
                    return ValueTask.CompletedTask;
                });

            var ids = chunk.Select(entry => entry.Item.Id).ToList();
            var metadata = await db.PhotoMetadata.Where(m => ids.Contains(m.MediaItemId)).ToDictionaryAsync(m => m.MediaItemId, cancellationToken);
            var thumbs = await db.Artworks.Where(a => ids.Contains(a.MediaItemId) && a.Type == ArtworkType.Thumb)
                .ToDictionaryAsync(a => a.MediaItemId, cancellationToken);
            var now = timeProvider.GetUtcNow().UtcDateTime;

            for (var i = 0; i < chunk.Length; i++)
            {
                var (file, item, outcome) = (chunk[i].File, chunk[i].Item, outcomes[i]);
                if (!metadata.TryGetValue(item.Id, out var photo))
                {
                    photo = new PhotoMetadata(item.Id, outcome.Format, outcome.IsSupported);
                    db.PhotoMetadata.Add(photo);
                }

                photo.SetFormat(outcome.Format, outcome.IsSupported);
                if (outcome.Info is { } info)
                {
                    photo.Update(info);
                    item.SetDateTaken(info.TakenAtLocal);
                }

                if (outcome.Grid is { } grid)
                {
                    if (thumbs.TryGetValue(item.Id, out var thumb))
                    {
                        thumb.Replace(ArtworkSource.PhotoFile, grid.CachePath, grid.Width, grid.Height, now);
                    }
                    else
                    {
                        db.Artworks.Add(Artwork.Create(item.Id, ArtworkType.Thumb, ArtworkSource.PhotoFile, grid.CachePath, grid.Width, grid.Height, now));
                    }
                }

                if (outcome.Error is { } error)
                {
                    file.RecordProbeFailure(error, now);
                    logger.LogWarning("Fotoğraf işlenemedi: {RelativePath}: {Error}", file.RelativePath, error);
                }
                else
                {
                    file.MarkImageProcessed(now);
                }
            }

            await using (await writeGate.AcquireAsync(cancellationToken))
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            processed += chunk.Length;
            progress.Report((double)processed / pending.Count, JobMessage.Of(JobMessageKind.ProbeProgress, processed, pending.Count));
        }

        logger.LogInformation("Fotoğraflar işlendi: {Count}", processed);
        return processed;
    }

    private Outcome Process(LibraryFolder folder, MediaFile file, Guid itemId, CancellationToken cancellationToken)
    {
        var (format, supported) = PhotoFileExtensions.Describe(file.RelativePath) ?? ("unknown", false);
        if (!supported)
        {
            return new Outcome(null, null, format, false, null);
        }

        try
        {
            var fullPath = folder.ResolveFullPath(file.RelativePath);
            var modifiedLocal = TimeZoneInfo.ConvertTimeFromUtc(file.ModifiedAt, timeProvider.LocalTimeZone);
            var info = imaging.Read(fullPath, modifiedLocal);
            if (info is null)
            {
                return new Outcome(null, null, format, true, "Görsel çözülemedi.");
            }

            var grid = imaging.RenderGrid(fullPath, itemId, cancellationToken);
            return new Outcome(info, grid, format, true, grid is null ? "Önizleme üretilemedi." : null);
        }
        catch (Exception exception) when (exception is DomainException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return new Outcome(null, null, format, true, exception.Message);
        }
    }
}
