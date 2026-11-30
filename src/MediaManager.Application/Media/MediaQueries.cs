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

/// <summary>
/// Dosya ayrıntısı. <c>RelativePath</c> klasöre göreli yoldur; mutlak yol istemciye gönderilmez (Database-Design §1).
/// <c>IsAvailable</c>: klasör çevrimiçi ve dosya mevcut.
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
    IReadOnlyList<StreamDetails> Streams);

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
    IReadOnlyList<FileDetails> Files);

/// <summary>
/// Medya listeleme ve detay sorguları. Bütün sorgular <see cref="MediaAccess.ItemsAsync"/> ile başlar (ADR-0015):
/// erişilemeyen öğe "yok" sayılır. Keyset sayfalama Phase 4/6'da büyük kütüphanelerle birlikte gelir.
/// </summary>
public sealed class MediaQueries(IMediaDbContext db, MediaAccess access)
{
    /// <summary>Kütüphanenin bütün öğeleri; sıralama veritabanında MM_TR collation ile yapılır (Türk alfabesi).</summary>
    public async Task<IReadOnlyList<MediaCard>> GetLibraryItemsAsync(Guid libraryId, CancellationToken cancellationToken) =>
        await ToCards((await access.ItemsAsync(cancellationToken))
                .Where(item => item.LibraryId == libraryId)
                .OrderBy(item => item.SortTitle))
            .ToListAsync(cancellationToken);

    /// <summary>Kütüphaneye en son eklenen öğeler (ana sayfa şeritleri).</summary>
    public async Task<IReadOnlyList<MediaCard>> GetRecentlyAddedAsync(Guid libraryId, int take, CancellationToken cancellationToken) =>
        await ToCards((await access.ItemsAsync(cancellationToken))
                .Where(item => item.LibraryId == libraryId)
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
        var item = await (await access.ItemsAsync(cancellationToken))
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

        var files = item.Files
            .OrderBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase)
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
            files);
    }
}
