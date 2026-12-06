using MediaManager.Application.Abstractions;
using MediaManager.Application.Playback;
using MediaManager.Application.Security;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Common;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Photos;

/// <summary>Galeri kartı: fotoğraf veya galeri videosu. <c>ThumbVersion</c> yoksa görsel henüz üretilmemiştir.</summary>
public sealed record GalleryItem(Guid Id, MediaItemKind Kind, string Title, DateTime? DateTaken, int? ThumbVersion, Guid? FileId, bool IsSupported);

/// <summary>Zaman çizelgesi sayfası (en yeni önce). <c>NextCursor</c> sonraki (daha eski) sayfa; son sayfada <see langword="null"/>.</summary>
public sealed record TimelinePage(Guid LibraryId, string LibraryName, IReadOnlyList<GalleryItem> Items, long? NextCursor, IReadOnlyList<GalleryItem> OnThisDay);

/// <summary>Albüm (klasör): kaynak klasör, göreli yol, ad, içindeki öğe sayısı (alt klasörler dahil) ve kapak.</summary>
public sealed record AlbumFolder(Guid RootId, string Path, string Name, int Count, GalleryItem? Cover);

/// <summary>Albüm sayfası: yol parçaları, alt albümler ve bu klasördeki öğeler.</summary>
public sealed record AlbumPage(
    Guid LibraryId, string LibraryName, Guid? RootId, string Path, IReadOnlyList<AlbumFolder> Trail, IReadOnlyList<AlbumFolder> Folders,
    IReadOnlyList<GalleryItem> Items);

/// <summary>Görüntüleyicinin bilgi paneli (EXIF). Konum saklanır ama gösterilmez (P0 §6A).</summary>
public sealed record PhotoDetails(
    Guid Id, string Title, MediaItemKind Kind, DateTime? DateTaken, bool DateFromExif, int Width, int Height, string? Format, long SizeBytes,
    string? Camera, string? Lens, double? FocalLengthMm, double? Aperture, string? ExposureTime, int? Iso, Guid? FileId, string Album);

/// <summary>Görüntüleyici görseli: tam yol, içerik türü ve değişiklik zamanı (ETag).</summary>
public sealed record PhotoImage(string FullPath, string ContentType, DateTime LastModifiedUtc);

/// <summary>
/// Galeri sorguları (İB 8.3–8.5). Bütün sorgular <see cref="MediaAccess.ItemsAsync"/> ile başlar: kütüphane erişimi ve ebeveyn
/// kuralları videolarla aynıdır. Zaman çizelgesi <c>(LibraryId, DateTaken)</c> indeksiyle keyset sayfalanır.
/// </summary>
public sealed class PhotoQueries(IMediaDbContext db, MediaAccess access, IMediaFileSystem fileSystem, IPhotoImaging imaging, TimeProvider timeProvider)
{
    public const int TimelinePageSize = 240;
    public const int OnThisDayLimit = 24;
    public const int MaxAlbumItems = 3000;

    /// <summary>Zaman çizelgesi; <paramref name="before"/> (tick) verilirse o andan eski öğeler.</summary>
    public async Task<TimelinePage?> GetTimelineAsync(Guid libraryId, long? before, CancellationToken cancellationToken)
    {
        if (await LibraryNameAsync(libraryId, cancellationToken) is not { } name)
        {
            return null;
        }

        var items = (await GalleryItemsAsync(libraryId, cancellationToken)).Where(item => item.DateTaken != null);
        var page = before is { } ticks ? items.Where(item => item.DateTaken < new DateTime(ticks)) : items;
        var ids = await page.OrderByDescending(item => item.DateTaken).ThenByDescending(item => item.Id)
            .Select(item => new { item.Id, item.DateTaken })
            .Take(TimelinePageSize + 1)
            .ToListAsync(cancellationToken);

        long? next = null;
        if (ids.Count > TimelinePageSize)
        {
            // Sayfa sınırı aynı ana denk gelen öğeleri bölmesin: sınırdaki zamanın bütün öğeleri bu sayfaya alınır.
            var boundary = ids[TimelinePageSize - 1].DateTaken!.Value;
            ids = ids.Where(row => row.DateTaken != boundary).ToList();
            var sameTime = await items.Where(item => item.DateTaken == boundary).Select(item => new { item.Id, item.DateTaken }).ToListAsync(cancellationToken);
            ids.AddRange(sameTime);
            next = boundary.Ticks;
        }

        var cards = await CardsAsync(ids.Select(row => row.Id).ToList(), cancellationToken);
        var ordered = cards.OrderByDescending(card => card.DateTaken).ThenByDescending(card => card.Id).ToList();
        var onThisDay = before is null ? await OnThisDayAsync(libraryId, cancellationToken) : [];
        return new TimelinePage(libraryId, name, ordered, next, onThisDay);
    }

    /// <summary>"Bu gün geçmişte": bugünün ay ve gününde, önceki yıllarda çekilmiş öğeler.</summary>
    public async Task<IReadOnlyList<GalleryItem>> OnThisDayAsync(Guid libraryId, CancellationToken cancellationToken)
    {
        var today = TimeZoneInfo.ConvertTimeFromUtc(timeProvider.GetUtcNow().UtcDateTime, timeProvider.LocalTimeZone);
        var ids = await (await GalleryItemsAsync(libraryId, cancellationToken))
            .Where(item => item.DateTaken != null && item.DateTaken.Value.Month == today.Month && item.DateTaken.Value.Day == today.Day
                && item.DateTaken.Value.Year < today.Year)
            .OrderByDescending(item => item.DateTaken)
            .Select(item => item.Id)
            .Take(OnThisDayLimit)
            .ToListAsync(cancellationToken);
        return (await CardsAsync(ids, cancellationToken)).OrderByDescending(card => card.DateTaken).ToList();
    }

    /// <summary>
    /// Albüm görünümü (albüm = klasör, P0 §6A). Kütüphanenin birden çok kaynak klasörü varsa kök sayfa onları listeler. Yol yalnızca
    /// kayıtlı dosya yollarıyla karşılaştırılır; dosya sistemine istemcinin yoluyla erişilmez.
    /// </summary>
    public async Task<AlbumPage?> GetAlbumAsync(Guid libraryId, Guid? rootId, string? path, CancellationToken cancellationToken)
    {
        if (await LibraryNameAsync(libraryId, cancellationToken) is not { } name)
        {
            return null;
        }

        var roots = await db.LibraryFolders.AsNoTracking().Where(folder => folder.LibraryId == libraryId)
            .OrderBy(folder => folder.Path).Select(folder => new { folder.Id, folder.Path }).ToListAsync(cancellationToken);
        if (rootId is null && roots.Count == 1)
        {
            rootId = roots[0].Id;
        }

        var visible = await GalleryItemsAsync(libraryId, cancellationToken);
        var files = from item in visible
                    from file in item.Files
                    where file.State == MediaFileState.Present
                    select new { item.Id, file.LibraryFolderId, file.RelativePath };

        if (rootId is not { } root)
        {
            var counts = await files.GroupBy(row => row.LibraryFolderId).Select(group => new { group.Key, Count = group.Count() })
                .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
            var albums = roots.Select(folder => new AlbumFolder(folder.Id, string.Empty, FolderName(folder.Path), counts.GetValueOrDefault(folder.Id), null)).ToList();
            return new AlbumPage(libraryId, name, null, string.Empty, [], albums, []);
        }

        var rootFolder = roots.FirstOrDefault(folder => folder.Id == root);
        if (rootFolder is null)
        {
            return null;
        }

        var directory = Normalize(path);
        var prefix = directory.Length == 0 ? string.Empty : directory + '\\';
        var rows = await files.Where(row => row.LibraryFolderId == root && (prefix.Length == 0 || row.RelativePath.StartsWith(prefix)))
            .Select(row => new { row.Id, row.RelativePath }).ToListAsync(cancellationToken);

        var direct = new List<(Guid Id, string Path)>();
        var subfolders = new SortedDictionary<string, (int Count, Guid First, string FirstPath)>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var row in rows)
        {
            var rest = row.RelativePath[prefix.Length..];
            var separator = rest.IndexOfAny(['\\', '/']);
            if (separator < 0)
            {
                direct.Add((row.Id, row.RelativePath));
                continue;
            }

            var child = rest[..separator];
            subfolders[child] = subfolders.TryGetValue(child, out var entry)
                ? (entry.Count + 1, string.Compare(row.RelativePath, entry.FirstPath, StringComparison.OrdinalIgnoreCase) < 0 ? row.Id : entry.First,
                    string.Compare(row.RelativePath, entry.FirstPath, StringComparison.OrdinalIgnoreCase) < 0 ? row.RelativePath : entry.FirstPath)
                : (1, row.Id, row.RelativePath);
        }

        var directIds = direct.OrderBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase).Take(MaxAlbumItems).Select(entry => entry.Id).ToList();
        var cards = (await CardsAsync(directIds.Concat(subfolders.Values.Select(value => value.First)).Distinct().ToList(), cancellationToken))
            .ToDictionary(card => card.Id);

        var folders = subfolders.Select(pair => new AlbumFolder(root, prefix + pair.Key, pair.Key, pair.Value.Count, cards.GetValueOrDefault(pair.Value.First))).ToList();
        var items = directIds.Where(cards.ContainsKey).Select(id => cards[id])
            .OrderBy(card => card.DateTaken ?? DateTime.MaxValue).ThenBy(card => card.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

        var trail = new List<AlbumFolder>();
        if (roots.Count > 1)
        {
            trail.Add(new AlbumFolder(root, string.Empty, FolderName(rootFolder.Path), 0, null));
        }

        var segments = directory.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < segments.Length; i++)
        {
            trail.Add(new AlbumFolder(root, string.Join('\\', segments[..(i + 1)]), segments[i], 0, null));
        }

        return new AlbumPage(libraryId, name, root, directory, trail, folders, items);
    }

    /// <summary>Görüntüleyici bilgi paneli; öğe görünmüyorsa <see langword="null"/>.</summary>
    public async Task<PhotoDetails?> GetDetailsAsync(Guid itemId, CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        var row = await (
                from item in items
                where item.Id == itemId && (item.Kind == MediaItemKind.Photo || item.Kind == MediaItemKind.Video)
                from file in item.Files
                select new
                {
                    item.Id, item.Title, item.Kind, item.DateTaken, FileId = file.Id, file.SizeBytes, file.RelativePath,
                    Photo = db.PhotoMetadata.FirstOrDefault(photo => photo.MediaItemId == item.Id),
                })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var photo = row.Photo;
        // "Canon" + "Canon EOS R6" → "Canon EOS R6"; "Apple" + "iPhone 15" → "Apple iPhone 15".
        var camera = (photo?.CameraMake, photo?.CameraModel) switch
        {
            ({ } make, { } model) when model.StartsWith(make, StringComparison.OrdinalIgnoreCase) => model,
            ({ } make, { } model) => $"{make} {model}",
            (var make, var model) => make ?? model,
        };
        return new PhotoDetails(
            row.Id, row.Title, row.Kind, row.DateTaken, photo?.TakenAtSource == Domain.Photos.TakenAtSource.Exif, photo?.Width ?? 0, photo?.Height ?? 0,
            photo?.Format, row.SizeBytes, camera, photo?.LensModel, photo?.FocalLengthMm, photo?.Aperture, photo?.ExposureTime,
            photo?.Iso, row.FileId, Path.GetDirectoryName(row.RelativePath) ?? string.Empty);
    }

    /// <summary>
    /// Görüntüleyici görseli (uzun kenar 2048 px; ilk istekte üretilir, ADR-0020). GIF animasyonu korunsun diye özgün dosya sunulur.
    /// Desteklenmeyen biçimde, görünmeyen öğede veya çevrimdışı kaynakta durum ve <see langword="null"/>.
    /// </summary>
    public async Task<(StreamLookupStatus Status, PhotoImage? Image)> GetViewImageAsync(Guid itemId, CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        var row = await (
                from item in items
                where item.Id == itemId && item.Kind == MediaItemKind.Photo
                from file in item.Files
                join folder in db.LibraryFolders on file.LibraryFolderId equals folder.Id
                select new
                {
                    file.RelativePath, file.State, file.ModifiedAt, FolderPath = folder.Path, folder.Status,
                    Photo = db.PhotoMetadata.Where(p => p.MediaItemId == item.Id).Select(p => new { p.Format, p.IsSupported }).FirstOrDefault(),
                })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null || row.State != MediaFileState.Present || row.Photo is not { IsSupported: true } photo)
        {
            return (StreamLookupStatus.NotFound, null);
        }

        if (row.Status == SourceStatus.Offline || !fileSystem.DirectoryExists(row.FolderPath))
        {
            return (StreamLookupStatus.SourceOffline, null);
        }

        string fullPath;
        try
        {
            fullPath = LibraryFolder.ResolveFullPath(row.FolderPath, row.RelativePath);
        }
        catch (DomainException)
        {
            return (StreamLookupStatus.NotFound, null);
        }

        if (fileSystem.GetFile(row.FolderPath, row.RelativePath) is not { } entry)
        {
            return (StreamLookupStatus.NotFound, null);
        }

        if (string.Equals(photo.Format, "gif", StringComparison.Ordinal))
        {
            return (StreamLookupStatus.Found, new PhotoImage(fullPath, "image/gif", entry.ModifiedAtUtc));
        }

        var view = await Task.Run(() => imaging.GetOrRenderView(fullPath, itemId, entry.ModifiedAtUtc, cancellationToken), cancellationToken);
        return view is null
            ? (StreamLookupStatus.NotFound, null)
            : (StreamLookupStatus.Found, new PhotoImage(view, "image/webp", File.GetLastWriteTimeUtc(view)));
    }

    private async Task<string?> LibraryNameAsync(Guid libraryId, CancellationToken cancellationToken) =>
        await (await access.LibrariesAsync(cancellationToken))
            .Where(library => library.Id == libraryId && library.Kind == LibraryKind.Photos)
            .Select(library => library.Name)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<IQueryable<MediaItem>> GalleryItemsAsync(Guid libraryId, CancellationToken cancellationToken) =>
        (await access.ItemsAsync(cancellationToken))
            .Where(item => item.LibraryId == libraryId && (item.Kind == MediaItemKind.Photo || item.Kind == MediaItemKind.Video) && item.ParentId == null);

    private async Task<List<GalleryItem>> CardsAsync(List<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        return await db.MediaItems.AsNoTracking()
            .Where(item => ids.Contains(item.Id))
            .Select(item => new GalleryItem(
                item.Id,
                item.Kind,
                item.Title,
                item.DateTaken,
                db.Artworks.Where(a => a.MediaItemId == item.Id && a.Type == ArtworkType.Thumb).Select(a => (int?)a.Version).FirstOrDefault(),
                item.Files.Select(file => (Guid?)file.Id).FirstOrDefault(),
                db.PhotoMetadata.Where(p => p.MediaItemId == item.Id).Select(p => (bool?)p.IsSupported).FirstOrDefault() ?? true))
            .ToListAsync(cancellationToken);
    }

    private static string Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        var segments = path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Where(segment => segment is not ("." or ".."))
            .ToArray();
        return string.Join('\\', segments);
    }

    private static string FolderName(string folderPath) =>
        Path.GetFileName(Path.TrimEndingDirectorySeparator(folderPath)) is { Length: > 0 } name ? name : folderPath;
}
