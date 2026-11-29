using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Common;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DomainArtwork = MediaManager.Domain.Artworks.Artwork;

namespace MediaManager.Application.Artworks;

/// <summary>
/// Video karelerinden kapak görselleri üretir (P0 §6, Architecture §6.5). Phase 3 kapsamı: kaynak yalnızca
/// video karesidir; kullanıcı ve yerel dosya kaynaklı görsellere dokunulmaz. Yerel görsel, gömülü kapak,
/// HDR tone mapping ve elle kare seçimi İB 6.6'da eklenir.
/// </summary>
public sealed class ArtworkService(
    IMediaDbContext db,
    IVideoFrameSource frameSource,
    IArtworkRenderer renderer,
    IDbWriteGate writeGate,
    IOptions<ArtworkOptions> options,
    TimeProvider timeProvider,
    ILogger<ArtworkService> logger)
{
    internal const int MaxParallelItems = 2;

    /// <returns>Görseli üretilen öğe sayısı.</returns>
    public async Task<int> GenerateMissingAsync(Guid libraryId, IJobProgress progress, CancellationToken cancellationToken)
    {
        var candidates = await PendingAsync(libraryId, cancellationToken);
        var rendered = new (Guid ItemId, TimeSpan FrameTime, IReadOnlyList<RenderedArtwork> Files)?[candidates.Count];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, candidates.Count),
            new ParallelOptions { MaxDegreeOfParallelism = MaxParallelItems, CancellationToken = cancellationToken },
            async (index, token) => rendered[index] = await RenderAsync(candidates[index], token));

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var itemIds = candidates.Select(c => c.ItemId).ToList();
        var existing = await db.Artworks.Where(a => itemIds.Contains(a.MediaItemId)).ToListAsync(cancellationToken);

        var generated = 0;
        foreach (var result in rendered.OfType<(Guid ItemId, TimeSpan FrameTime, IReadOnlyList<RenderedArtwork> Files)>())
        {
            foreach (var file in result.Files)
            {
                var current = existing.SingleOrDefault(a => a.MediaItemId == result.ItemId && a.Type == file.Type);
                if (current is null)
                {
                    db.Artworks.Add(DomainArtwork.Create(result.ItemId, file.Type, ArtworkSource.VideoFrame, file.CachePath, file.Width, file.Height, now, result.FrameTime));
                }
                else if (current.Source == ArtworkSource.VideoFrame)
                {
                    current.Replace(ArtworkSource.VideoFrame, file.CachePath, file.Width, file.Height, now, result.FrameTime);
                }
            }

            generated++;
        }

        await using (await writeGate.AcquireAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        progress.Report(1, JobMessage.Of(JobMessageKind.ArtworkCompleted, generated));
        logger.LogInformation("Kapak üretimi: {Generated}/{Candidates} öğe", generated, candidates.Count);
        return generated;
    }

    private sealed record PendingItem(Guid ItemId, string FolderPath, string RelativePath, int VideoStreamIndex, long DurationTicks);

    /// <summary>Posteri olmayan, analizi başarılı bir video akışı olan ve klasörü çevrimiçi öğeler.</summary>
    private async Task<List<PendingItem>> PendingAsync(Guid libraryId, CancellationToken cancellationToken)
    {
        var rows = await (
                from item in db.MediaItems
                where item.LibraryId == libraryId
                    && !db.Artworks.Any(a => a.MediaItemId == item.Id && a.Type == ArtworkType.Poster)
                from file in item.Files
                join folder in db.LibraryFolders on file.LibraryFolderId equals folder.Id
                where folder.Status == SourceStatus.Online && file.ProbedAt != null && file.ProbeError == null && file.DurationTicks != null
                select new
                {
                    ItemId = item.Id,
                    FolderPath = folder.Path,
                    file.RelativePath,
                    DurationTicks = file.DurationTicks!.Value,
                    VideoStreamIndex = file.Streams
                        .Where(s => s.Type == MediaStreamType.Video && !s.IsAttachedPicture)
                        .OrderBy(s => s.StreamIndex)
                        .Select(s => (int?)s.StreamIndex)
                        .FirstOrDefault(),
                })
            .ToListAsync(cancellationToken);

        return rows
            .Where(row => row.VideoStreamIndex is not null)
            .GroupBy(row => row.ItemId)
            .Select(group => group.First())
            .Select(row => new PendingItem(row.ItemId, row.FolderPath, row.RelativePath, row.VideoStreamIndex!.Value, row.DurationTicks))
            .ToList();
    }

    private async Task<(Guid, TimeSpan, IReadOnlyList<RenderedArtwork>)?> RenderAsync(PendingItem item, CancellationToken cancellationToken)
    {
        string videoPath;
        try
        {
            // Klasör yolu ve göreli yol veritabanından gelir; yine de klasör dışına çıkmadığı doğrulanır (S3).
            videoPath = LibraryFolder.ResolveFullPath(item.FolderPath, item.RelativePath);
        }
        catch (DomainException exception)
        {
            logger.LogWarning("Kapak üretilemedi (geçersiz yol): {RelativePath}: {Reason}", item.RelativePath, exception.Message);
            return null;
        }

        var duration = TimeSpan.FromTicks(item.DurationTicks);
        IVideoFrame? fallback = null;
        try
        {
            foreach (var time in FrameSelectionPolicy.Candidates(duration, options.Value.FrameSeconds))
            {
                var frame = await frameSource.CaptureAsync(videoPath, item.VideoStreamIndex, time, cancellationToken);
                if (frame is null)
                {
                    continue;
                }

                if (FrameSelectionPolicy.IsUsable(frame.Statistics))
                {
                    using (frame)
                    {
                        return (item.ItemId, frame.Time, await renderer.RenderFromFrameAsync(frame, item.ItemId, cancellationToken));
                    }
                }

                // Hiçbir aday kullanılabilir değilse ilk alınan kare kullanılır (P0 §6).
                if (fallback is null)
                {
                    fallback = frame;
                }
                else
                {
                    frame.Dispose();
                }
            }

            if (fallback is not null)
            {
                return (item.ItemId, fallback.Time, await renderer.RenderFromFrameAsync(fallback, item.ItemId, cancellationToken));
            }

            logger.LogWarning("Kapak için kare çıkarılamadı: {Video}", videoPath);
            return null;
        }
        finally
        {
            fallback?.Dispose();
        }
    }
}
