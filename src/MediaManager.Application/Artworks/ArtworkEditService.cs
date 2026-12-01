using MediaManager.Application.Abstractions;
using MediaManager.Application.Metadata;
using MediaManager.Application.Security;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Common;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using DomainArtwork = MediaManager.Domain.Artworks.Artwork;

namespace MediaManager.Application.Artworks;

/// <summary>Kapak düzenleme sayfasının durumu. <c>Duration</c> kare seçilebilecek videonun süresi; video yoksa <c>null</c>.</summary>
public sealed record ArtworkEditState(
    Guid ItemId, MediaItemKind Kind, TimeSpan? Duration, int? PosterVersion, int? BackdropVersion, bool HasUserArtwork);

/// <summary>Kapak düzenleme hatası; arayüz kendi dilinde gösterir.</summary>
public enum ArtworkEditError
{
    NotFound,
    Forbidden,

    /// <summary>Kare alınabilecek çevrimiçi video yok.</summary>
    NoVideo,

    /// <summary>Seçilen zamanda kare çıkarılamadı.</summary>
    FrameFailed,

    /// <summary>Yüklenen dosya sınırdan büyük (<see cref="ArtworkEditService.MaxUploadBytes"/>).</summary>
    TooLarge,

    /// <summary>Yüklenen dosya görsel değil, bozuk veya piksel sınırını aşıyor.</summary>
    NotAnImage,

    /// <summary>Yüklemede yalnızca poster veya backdrop seçilebilir.</summary>
    InvalidType,
}

/// <summary>
/// Kapak görsellerinin elle düzenlenmesi (P0 §6, İB 6.6b). Yetki metadata düzenlemeyle aynıdır (K2,
/// <see cref="UserAccessContext.CanEditMetadata"/>); öğe erişim filtresinden geçer (ADR-0015).
/// <list type="bullet">
/// <item>Kare seçimi: seçilen zamandaki kareden poster, backdrop ve thumb üretilir (kullanıcı kararı).</item>
/// <item>Yükleme (Risks.md S12): en fazla 20 MB; görsel olarak doğrulanır ve yeniden kodlanır, gömülü veri atılır. Poster yalnızca
/// posteri, backdrop backdrop ve thumb'ı değiştirir (kullanıcı kararı).</item>
/// <item>Kullanıcı görselleri otomatik üretimde hiç değiştirilmez. "Otomatiğe dön" onları siler ve kapak işini kuyruğa alır.</item>
/// </list>
/// </summary>
public sealed class ArtworkEditService(
    IMediaDbContext db,
    MediaAccess access,
    IVideoFrameSource frameSource,
    IArtworkRenderer renderer,
    IJobQueue jobQueue,
    AppPaths paths,
    TimeProvider timeProvider,
    ILogger<ArtworkEditService> logger)
{
    /// <summary>Yüklenebilecek en büyük görsel (S12).</summary>
    public const long MaxUploadBytes = 20 * 1024 * 1024;

    /// <summary>Önizleme karesinin genişliği.</summary>
    public const int PreviewWidth = 640;

    public async Task<bool> CanEditAsync(CancellationToken cancellationToken) =>
        (await access.GetContextAsync(cancellationToken)).CanEditMetadata;

    public async Task<ArtworkEditState?> GetAsync(Guid itemId, CancellationToken cancellationToken)
    {
        if (!await CanEditAsync(cancellationToken) || await VisibleItemAsync(itemId, cancellationToken) is not { } item)
        {
            return null;
        }

        var source = await SourceVideoAsync(item, cancellationToken);
        var artworks = await db.Artworks.AsNoTracking().Where(a => a.MediaItemId == itemId).ToListAsync(cancellationToken);
        return new ArtworkEditState(
            item.Id,
            item.Kind,
            source?.File.DurationTicks is { } ticks ? TimeSpan.FromTicks(ticks) : null,
            artworks.SingleOrDefault(a => a.Type == ArtworkType.Poster)?.Version,
            artworks.SingleOrDefault(a => a.Type == ArtworkType.Backdrop)?.Version,
            artworks.Any(a => a.Source == ArtworkSource.User));
    }

    /// <summary>Seçilen zamandaki karenin önizlemesi (WebP); öğe veya kare yoksa <see langword="null"/>.</summary>
    public async Task<byte[]?> PreviewAsync(Guid itemId, TimeSpan time, CancellationToken cancellationToken)
    {
        if (!await CanEditAsync(cancellationToken) || await VisibleItemAsync(itemId, cancellationToken) is not { } item)
        {
            return null;
        }

        using var frame = await CaptureAsync(item, time, cancellationToken);
        return frame is null ? null : await renderer.RenderPreviewAsync(frame, PreviewWidth, cancellationToken);
    }

    public async Task<ArtworkEditError?> UseFrameAsync(Guid itemId, TimeSpan time, CancellationToken cancellationToken)
    {
        if (!await CanEditAsync(cancellationToken))
        {
            return ArtworkEditError.Forbidden;
        }

        if (await VisibleItemAsync(itemId, cancellationToken) is not { } item)
        {
            return ArtworkEditError.NotFound;
        }

        if (await SourceVideoAsync(item, cancellationToken) is null)
        {
            return ArtworkEditError.NoVideo;
        }

        using var frame = await CaptureAsync(item, time, cancellationToken);
        if (frame is null)
        {
            return ArtworkEditError.FrameFailed;
        }

        var rendered = await renderer.RenderAsync(frame, itemId, [ArtworkType.Poster, ArtworkType.Backdrop, ArtworkType.Thumb], cancellationToken);
        await SaveAsync(itemId, rendered, frame.Time, cancellationToken);
        return null;
    }

    /// <param name="itemId">Öğe.</param>
    /// <param name="type">Poster veya backdrop (backdrop thumb'ı da değiştirir).</param>
    /// <param name="content">Yüklenen dosya; en fazla <see cref="MaxUploadBytes"/> bayt okunur.</param>
    /// <param name="cancellationToken">İptal.</param>
    public async Task<ArtworkEditError?> UploadAsync(Guid itemId, ArtworkType type, Stream content, CancellationToken cancellationToken)
    {
        if (!await CanEditAsync(cancellationToken))
        {
            return ArtworkEditError.Forbidden;
        }

        if (type is not (ArtworkType.Poster or ArtworkType.Backdrop))
        {
            return ArtworkEditError.InvalidType;
        }

        if (await VisibleItemAsync(itemId, cancellationToken) is null)
        {
            return ArtworkEditError.NotFound;
        }

        // Dosya rastgele adla geçici dizine yazılır (wwwroot dışında); sınırı aşan dosya tamamen okunmaz.
        var directory = Path.Combine(paths.Cache, "tmp");
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $"{Guid.CreateVersion7():N}.upload");
        try
        {
            await using (var target = File.Create(temporary))
            {
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    total += read;
                    if (total > MaxUploadBytes)
                    {
                        return ArtworkEditError.TooLarge;
                    }

                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
            }

            if (await renderer.SaveUploadAsync(temporary, itemId, type, cancellationToken) is not { } upload)
            {
                return ArtworkEditError.NotAnImage;
            }

            ArtworkType[] types = type == ArtworkType.Poster ? [ArtworkType.Poster] : [ArtworkType.Backdrop, ArtworkType.Thumb];
            if (await renderer.RenderFromFileAsync(upload, itemId, types, cancellationToken) is not { } rendered)
            {
                return ArtworkEditError.NotAnImage;
            }

            await SaveAsync(itemId, rendered, frameTime: null, cancellationToken);
            return null;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Kullanıcı görsellerini kaldırır ve otomatik üretimi kuyruğa alır.</summary>
    public async Task<ArtworkEditError?> ResetAsync(Guid itemId, CancellationToken cancellationToken)
    {
        if (!await CanEditAsync(cancellationToken))
        {
            return ArtworkEditError.Forbidden;
        }

        if (await VisibleItemAsync(itemId, cancellationToken) is not { } item)
        {
            return ArtworkEditError.NotFound;
        }

        db.Artworks.RemoveRange(await db.Artworks.Where(a => a.MediaItemId == itemId && a.Source == ArtworkSource.User).ToListAsync(cancellationToken));
        await db.SaveChangesAsync(cancellationToken);
        await jobQueue.EnqueueAsync(JobKind.ArtworkBatch, JobPriority.High, item.LibraryId, requestedByUserId: null, cancellationToken);
        return null;
    }

    private async Task SaveAsync(Guid itemId, IReadOnlyList<RenderedArtwork> rendered, TimeSpan? frameTime, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var existing = await db.Artworks.Where(a => a.MediaItemId == itemId).ToDictionaryAsync(a => a.Type, cancellationToken);
        foreach (var file in rendered)
        {
            if (existing.TryGetValue(file.Type, out var current))
            {
                current.Replace(ArtworkSource.User, file.CachePath, file.Width, file.Height, now, frameTime);
            }
            else
            {
                db.Artworks.Add(DomainArtwork.Create(itemId, file.Type, ArtworkSource.User, file.CachePath, file.Width, file.Height, now, frameTime));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Kapak görseli elle değiştirildi: {ItemId} ({Types})", itemId, string.Join(",", rendered.Select(r => r.Type)));
    }

    private async Task<IVideoFrame?> CaptureAsync(MediaItem item, TimeSpan time, CancellationToken cancellationToken)
    {
        if (await SourceVideoAsync(item, cancellationToken) is not { } source || source.File.DurationTicks is not { } ticks)
        {
            return null;
        }

        var stream = source.File.Streams.Where(s => s.Type == MediaStreamType.Video && !s.IsAttachedPicture).OrderBy(s => s.StreamIndex).FirstOrDefault();
        if (stream is null)
        {
            return null;
        }

        var clamped = TimeSpan.FromTicks(Math.Clamp(time.Ticks, 0, Math.Max(0, ticks - TimeSpan.TicksPerSecond)));
        try
        {
            var path = LibraryFolder.ResolveFullPath(source.Folder.Path, source.File.RelativePath);
            return await frameSource.CaptureAsync(path, stream.StreamIndex, clamped, stream.HdrFormat, cancellationToken);
        }
        catch (DomainException)
        {
            return null;
        }
    }

    private async Task<MediaItem?> VisibleItemAsync(Guid itemId, CancellationToken cancellationToken) =>
        await (await access.ItemsAsync(cancellationToken)).AnyAsync(i => i.Id == itemId, cancellationToken)
            ? await db.MediaItems.AsNoTracking().Include(i => i.Files).ThenInclude(f => f.Streams).SingleAsync(i => i.Id == itemId, cancellationToken)
            : null;

    /// <summary>Kare kaynağı: öğenin ana dosyası; dizi ve sezonda ilk normal sezonun ilk bölümü. Klasör çevrimiçi olmalı.</summary>
    private async Task<(MediaFile File, LibraryFolder Folder)?> SourceVideoAsync(MediaItem item, CancellationToken cancellationToken)
    {
        IEnumerable<MediaFile> candidates = item.Files;
        if (item.Kind is MediaItemKind.Series or MediaItemKind.Season)
        {
            var episodes = await db.MediaItems.AsNoTracking()
                .Include(e => e.Files).ThenInclude(f => f.Streams)
                .Where(e => e.Kind == MediaItemKind.Episode && (item.Kind == MediaItemKind.Series ? e.SeriesId == item.Id : e.ParentId == item.Id))
                .ToListAsync(cancellationToken);
            var seasonIds = episodes.Select(e => e.ParentId).OfType<Guid>().Distinct().ToList();
            var seasons = await db.MediaItems.AsNoTracking().Where(s => seasonIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.IndexNumber ?? 0, cancellationToken);
            candidates = episodes
                .OrderBy(e => e.ParentId is { } s && seasons.TryGetValue(s, out var n) ? (n == Season.Specials ? int.MaxValue : n) : int.MaxValue)
                .ThenBy(e => e.IndexNumber ?? int.MaxValue)
                .SelectMany(e => e.Files.Where(f => f.State == MediaFileState.Present).Take(1));
        }

        var folderIds = candidates.Select(f => f.LibraryFolderId).Distinct().ToList();
        var online = await db.LibraryFolders.AsNoTracking()
            .Where(f => folderIds.Contains(f.Id) && f.Status == SourceStatus.Online)
            .ToDictionaryAsync(f => f.Id, cancellationToken);
        var file = item.Kind is MediaItemKind.Series or MediaItemKind.Season
            ? candidates.FirstOrDefault(f => online.ContainsKey(f.LibraryFolderId) && f.DurationTicks is not null)
            : MetadataFiles.Primary(candidates.Where(f => online.ContainsKey(f.LibraryFolderId) && f.DurationTicks is not null));
        return file is null ? null : (file, online[file.LibraryFolderId]);
    }
}
