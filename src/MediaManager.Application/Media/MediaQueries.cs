using MediaManager.Application.Abstractions;
using MediaManager.Application.Security;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Media;

/// <summary>
/// Liste kartı. Görsel sürümleri <c>/api/img/...?v=</c> için kullanılır; görsel yoksa <c>null</c>.
/// <c>IsOffline</c>: öğenin oynatılabilir dosyası yok (dosyaların hiçbiri çevrimiçi bir klasörde mevcut değil; ADR-0028 D6).
/// </summary>
public sealed record MediaCard(Guid Id, string Title, int? Year, MediaItemKind Kind, int? PosterVersion, int? ThumbVersion, bool IsOffline);

/// <summary>Film veya dizinin ekstrası (fragman, kamera arkası …); içerik sayfasında listelenir.</summary>
public sealed record ExtraCard(Guid Id, string Title, ExtraType Type, int? ThumbVersion, bool IsOffline);

public sealed record StreamDetails(
    MediaStreamType Type,
    string Codec,
    string? Language,
    string? Title,
    int? Width,
    int? Height,
    int? BitDepth,
    HdrFormat Hdr,
    int? Channels,
    bool IsDefault,
    bool IsForced,
    bool IsImageSubtitle);

/// <summary>Videonun yanındaki harici altyazı. <c>Language</c> ISO 639-2/B kodudur; belirtilmemişse <c>null</c>.</summary>
public sealed record ExternalSubtitleDetails(string RelativePath, string Format, string? Language, bool IsForced, bool IsDefault, bool IsHearingImpaired);

/// <summary>
/// Dosya ayrıntısı. <c>RelativePath</c> klasöre göreli yoldur; mutlak yol istemciye gönderilmez (Database-Design §1).
/// <c>IsAvailable</c>: klasör çevrimiçi ve dosya mevcut. <c>VersionLabel</c> ve <c>PartNumber</c> aynı filmin sürümlerini ve
/// parçalarını ayırt eder.
/// </summary>
public sealed record FileDetails(
    Guid Id,
    string RelativePath,
    long SizeBytes,
    string? Container,
    TimeSpan? Duration,
    string? ProbeError,
    bool IsProbed,
    bool IsAvailable,
    IReadOnlyList<StreamDetails> Streams,
    string? VersionLabel = null,
    int? PartNumber = null,
    IReadOnlyList<ExternalSubtitleDetails>? ExternalSubtitles = null);

/// <summary>
/// İçerik ayrıntısı. Ekstralarda <c>ParentId</c>/<c>ParentTitle</c> ait olunan içeriği (kullanıcı görebiliyorsa) ve
/// <c>ExtraType</c> türü verir; ana içerikte <c>Extras</c> ekstraları listeler.
/// </summary>
public sealed record MediaDetails(
    Guid Id,
    Guid LibraryId,
    string LibraryName,
    string Title,
    int? Year,
    MediaItemKind Kind,
    int? PosterVersion,
    int? BackdropVersion,
    int? ThumbVersion,
    IReadOnlyList<FileDetails> Files,
    Guid? ParentId = null,
    string? ParentTitle = null,
    ExtraType? ExtraType = null,
    IReadOnlyList<ExtraCard>? Extras = null);

/// <summary>
/// Medya listeleme ve detay sorguları. Bütün sorgular <see cref="MediaAccess.ItemsAsync"/> ile başlar (ADR-0015):
/// erişilemeyen öğe "yok" sayılır. Ekstralar listelerde gösterilmez; ait oldukları içeriğin sayfasında listelenir.
/// Keyset sayfalama büyük kütüphanelerle birlikte gelir.
/// </summary>
public sealed class MediaQueries(IMediaDbContext db, MediaAccess access)
{
    /// <summary>Kütüphanenin bütün öğeleri; sıralama veritabanında MM_TR collation ile yapılır (Türk alfabesi).</summary>
    public async Task<IReadOnlyList<MediaCard>> GetLibraryItemsAsync(Guid libraryId, CancellationToken cancellationToken) =>
        await ToCards((await access.ItemsAsync(cancellationToken))
                .Where(item => item.LibraryId == libraryId && item.ParentId == null)
                .OrderBy(item => item.SortTitle))
            .ToListAsync(cancellationToken);

    /// <summary>Kütüphaneye en son eklenen öğeler (ana sayfa şeritleri).</summary>
    public async Task<IReadOnlyList<MediaCard>> GetRecentlyAddedAsync(Guid libraryId, int take, CancellationToken cancellationToken) =>
        await ToCards((await access.ItemsAsync(cancellationToken))
                .Where(item => item.LibraryId == libraryId && item.ParentId == null)
                .OrderByDescending(item => item.DateAdded)
                .ThenBy(item => item.SortTitle)
                .Take(take))
            .ToListAsync(cancellationToken);

    /// <summary>Kart projeksiyonu: görsel sürümleri ve çevrimdışı durumu (çevrimiçi klasörde mevcut dosyası yok).</summary>
    private IQueryable<MediaCard> ToCards(IQueryable<MediaItem> items) =>
        items.Select(item => new MediaCard(
                item.Id,
                item.Title,
                item.Year,
                item.Kind,
                db.Artworks.Where(a => a.MediaItemId == item.Id && a.Type == ArtworkType.Poster).Select(a => (int?)a.Version).FirstOrDefault(),
                db.Artworks.Where(a => a.MediaItemId == item.Id && a.Type == ArtworkType.Thumb).Select(a => (int?)a.Version).FirstOrDefault(),
                !item.Files.Any(file => file.State == MediaFileState.Present
                    && db.LibraryFolders.Any(folder => folder.Id == file.LibraryFolderId && folder.Status == SourceStatus.Online))));

    public async Task<MediaDetails?> GetItemAsync(Guid itemId, CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        var item = await items
            .Include(i => i.Files).ThenInclude(f => f.Streams)
            .SingleOrDefaultAsync(i => i.Id == itemId, cancellationToken);
        if (item is null)
        {
            return null;
        }

        var library = await db.MediaLibraries.AsNoTracking().Where(l => l.Id == item.LibraryId).Select(l => l.Name).SingleAsync(cancellationToken);
        var folderIds = item.Files.Select(f => f.LibraryFolderId).ToList();
        var onlineFolders = await db.LibraryFolders.AsNoTracking()
            .Where(f => folderIds.Contains(f.Id) && f.Status == SourceStatus.Online)
            .Select(f => f.Id)
            .ToListAsync(cancellationToken);
        var artworks = await db.Artworks.AsNoTracking()
            .Where(a => a.MediaItemId == itemId)
            .ToDictionaryAsync(a => a.Type, a => a.Version, cancellationToken);
        var fileIds = item.Files.Select(f => f.Id).ToList();
        var subtitles = (await db.ExternalSubtitles.AsNoTracking()
                .Where(s => fileIds.Contains(s.MediaFileId))
                .ToListAsync(cancellationToken))
            .ToLookup(s => s.MediaFileId);
        var parentTitle = item.ParentId is { } parentId
            ? await items.Where(p => p.Id == parentId).Select(p => p.Title).SingleOrDefaultAsync(cancellationToken)
            : null;
        var extras = await items
            .Where(extra => extra.ParentId == itemId)
            .OrderBy(extra => extra.ExtraType).ThenBy(extra => extra.SortTitle)
            .Select(extra => new ExtraCard(
                extra.Id,
                extra.Title,
                extra.ExtraType ?? ExtraType.Other,
                db.Artworks.Where(a => a.MediaItemId == extra.Id && a.Type == ArtworkType.Thumb).Select(a => (int?)a.Version).FirstOrDefault(),
                !extra.Files.Any(file => file.State == MediaFileState.Present
                    && db.LibraryFolders.Any(folder => folder.Id == file.LibraryFolderId && folder.Status == SourceStatus.Online))))
            .ToListAsync(cancellationToken);

        // Sürümler etikete, parçalar numaraya göre; etiketsiz ana sürüm önce.
        var files = item.Files
            .OrderBy(f => f.VersionLabel is not null)
            .ThenBy(f => f.VersionLabel, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(f => f.PartNumber ?? 0)
            .ThenBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase)
            .Select(f => new FileDetails(
                f.Id,
                f.RelativePath,
                f.SizeBytes,
                f.Container,
                f.DurationTicks is { } ticks ? TimeSpan.FromTicks(ticks) : null,
                f.ProbeError,
                f.ProbedAt is not null,
                f.State == MediaFileState.Present && onlineFolders.Contains(f.LibraryFolderId),
                f.Streams.OrderBy(s => s.StreamIndex)
                    .Select(s => new StreamDetails(s.Type, s.Codec, s.Language, s.Title, s.Width, s.Height, s.BitDepth, s.HdrFormat, s.Channels, s.IsDefault, s.IsForced, s.IsImageSubtitle))
                    .ToList(),
                f.VersionLabel,
                f.PartNumber,
                subtitles[f.Id]
                    .OrderBy(s => s.RelativePath, StringComparer.OrdinalIgnoreCase)
                    .Select(s => new ExternalSubtitleDetails(s.RelativePath, s.Format, s.Language, s.IsForced, s.IsDefault, s.IsHearingImpaired))
                    .ToList()))
            .ToList();

        return new MediaDetails(
            item.Id,
            item.LibraryId,
            library,
            item.Title,
            item.Year,
            item.Kind,
            artworks.TryGetValue(ArtworkType.Poster, out var poster) ? poster : null,
            artworks.TryGetValue(ArtworkType.Backdrop, out var backdrop) ? backdrop : null,
            artworks.TryGetValue(ArtworkType.Thumb, out var thumb) ? thumb : null,
            files,
            item.ParentId,
            parentTitle,
            item.ExtraType,
            extras);
    }
}
