using System.Globalization;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Security;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Media;

/// <summary>
/// Liste kartı. Görsel sürümleri <c>/api/img/...?v=</c> için kullanılır; görsel yoksa <c>null</c>.
/// <c>IsOffline</c>: öğenin oynatılabilir dosyası yok (dosyaların hiçbiri çevrimiçi bir klasörde mevcut değil; ADR-0028 D6). Dizide
/// bölümlerinin dosyalarına bakılır.
/// </summary>
public sealed record MediaCard(
    Guid Id, string Title, int? Year, MediaItemKind Kind, int? PosterVersion, int? ThumbVersion, bool IsOffline);

/// <summary>Kütüphane sayfası: kartlar, toplam öğe, geçerli sayfa (1'den) ve sayfa sayısı (en az 1).</summary>
public sealed record LibraryItemsPage(IReadOnlyList<MediaCard> Items, int Total, int Page, int PageCount);

/// <summary>Dizi sayfasındaki sezon seçeneği. <c>Number</c> 0 ise özel bölümler.</summary>
public sealed record SeasonSummary(Guid Id, int Number, int EpisodeCount);

/// <summary>
/// Dizi sayfasındaki bölüm satırı. <c>Number</c> yoksa yayın tarihli bölümdür; <c>Title</c> boşsa arayüz "N. Bölüm" gösterir.
/// <c>ProgressPercent</c> kullanıcının yarım kalan izlemesidir.
/// </summary>
public sealed record EpisodeSummary(
    Guid Id, int? Number, int? NumberEnd, DateOnly? AirDate, string Title, TimeSpan? Duration, int? ThumbVersion, bool IsAvailable,
    bool IsPlayed, int? ProgressPercent);

/// <summary>
/// Dizi sayfası (İB 6.4a): seçilen sezonun bölümleri.
/// <c>SelectedSeason</c> istenen sezon yoksa ilk normal sezondur (özel bölümler en sonda). <c>PlayedEpisodeCount</c> kullanıcının
/// izlediği bölüm sayısıdır.
/// </summary>
public sealed record SeriesDetails(
    Guid Id,
    Guid LibraryId,
    string LibraryName,
    string Title,
    int? Year,
    int? PosterVersion,
    int? BackdropVersion,
    int? ThumbVersion,
    IReadOnlyList<SeasonSummary> Seasons,
    SeasonSummary? SelectedSeason,
    IReadOnlyList<EpisodeSummary> Episodes,
    IReadOnlyList<ExtraCard> Extras,
    int PlayedEpisodeCount = 0,
    ItemMetadata? Metadata = null);

/// <summary>İçerikteki kişi: oyuncu, yönetmen … (<c>Character</c> oyuncunun canlandırdığı karakter).</summary>
public sealed record PersonCredit(Guid PersonId, string Name, PersonRole Role, string? Character);

/// <summary>Kütüphane filtresi seçenekleri: türler ve etiketler (adlar).</summary>
public sealed record LibraryFilters(IReadOnlyList<string> Genres, IReadOnlyList<string> Tags);

/// <summary>Kişinin bir içerikteki görevi; oyuncuysa karakteri.</summary>
public sealed record PersonCreditCard(MediaCard Card, string? Character);

/// <summary>Kişinin bir görevdeki içerikleri (en yeni önce).</summary>
public sealed record PersonCreditGroup(PersonRole Role, IReadOnlyList<PersonCreditCard> Items);

/// <summary>Kişi sayfası.</summary>
public sealed record PersonDetails(Guid Id, string Name, IReadOnlyList<PersonCreditGroup> Groups);

/// <summary>Koleksiyon listesi satırı; <c>Cover</c> ilk içeriğin kartı (görseli için).</summary>
public sealed record CollectionSummary(Guid Id, string Name, int ItemCount, MediaCard? Cover);

/// <summary>Koleksiyon sayfası.</summary>
public sealed record CollectionDetails(Guid Id, string Name, IReadOnlyList<MediaCard> Items);

/// <summary>Öğenin üyesi olduğu koleksiyon.</summary>
public sealed record CollectionLink(Guid Id, string Name);

/// <summary>
/// Yerel metadata (İB 6.5a): açıklama, türler, etiketler, kişiler, ülke kodları (ISO 3166-1), orijinal dil (ISO 639-2), kişisel puan,
/// koleksiyonlar. Adların çevirisi arayüzdedir.
/// </summary>
public sealed record ItemMetadata(
    string? OriginalTitle,
    string? Overview,
    int? PersonalRating,
    string? OriginalLanguage,
    IReadOnlyList<string> Genres,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Countries,
    IReadOnlyList<PersonCredit> People,
    IReadOnlyList<CollectionLink> Collections);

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
    bool IsImageSubtitle,
    int StreamIndex = 0);

/// <summary>Videonun yanındaki harici altyazı. <c>Language</c> ISO 639-2/B kodudur; belirtilmemişse <c>null</c>.</summary>
public sealed record ExternalSubtitleDetails(
    string RelativePath, string Format, string? Language, bool IsForced, bool IsDefault, bool IsHearingImpaired, Guid Id = default);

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
    IReadOnlyList<ExternalSubtitleDetails>? ExternalSubtitles = null,
    IReadOnlyList<ChapterDetails>? Chapters = null,
    IReadOnlyList<SegmentDetails>? Segments = null);

/// <summary>Atlanabilir bölüm (İB 7.7): tür, başlangıç ve bitiş.</summary>
public sealed record SegmentDetails(MediaSegmentType Type, TimeSpan Start, TimeSpan End);

/// <summary>Bölüm işareti (İB 7.1): başlangıç ve başlık (yoksa arayüz sıra numarası gösterir).</summary>
public sealed record ChapterDetails(TimeSpan Start, string? Title);

/// <summary>
/// İçerik ayrıntısı. Ekstralarda <c>ParentId</c>/<c>ParentTitle</c> ait olunan içeriği (kullanıcı görebiliyorsa) ve
/// <c>ExtraType</c> türü verir; ana içerikte <c>Extras</c> ekstraları listeler. Sezon ve bölümde <c>SeriesId</c>/<c>SeriesTitle</c>
/// diziyi, <c>SeasonNumber</c> sezonu, <c>IndexNumber</c>/<c>IndexNumberEnd</c>/<c>PremiereDate</c> bölümü tanımlar.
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
    IReadOnlyList<ExtraCard>? Extras = null,
    Guid? SeriesId = null,
    string? SeriesTitle = null,
    int? SeasonNumber = null,
    int? IndexNumber = null,
    int? IndexNumberEnd = null,
    DateOnly? PremiereDate = null,
    ItemMetadata? Metadata = null);

/// <summary>
/// Medya listeleme ve detay sorguları. Bütün sorgular <see cref="MediaAccess.ItemsAsync"/> ile başlar (ADR-0015):
/// erişilemeyen öğe "yok" sayılır. Ekstralar listelerde gösterilmez; ait oldukları içeriğin sayfasında listelenir.
/// Kütüphane listesi sayfalıdır (İB 6.9).
/// </summary>
public sealed class MediaQueries(IMediaDbContext db, MediaAccess access)
{
    /// <summary>Kütüphane sayfasında bir sayfadaki kart sayısı (Risks §2.1 "Kütüphane sayfası (60 öğe)").</summary>
    public const int LibraryPageSize = 60;

    /// <summary>
    /// Kütüphanenin bir sayfası (İB 6.9); tür ve/veya etikete göre süzülebilir (ad büyük/küçük harf ve Türkçe karakterden bağımsız
    /// eşleşir). Sıralama veritabanında MM_TR collation ile yapılır (Türk alfabesi). Önce sayfanın kimlikleri seçilir, kart
    /// projeksiyonu (görsel ve çevrimdışı alt sorguları) yalnızca o kimlikler için çalışır. Aralık dışı sayfa son sayfaya çekilir.
    /// </summary>
    /// <param name="libraryId">Kütüphane.</param>
    /// <param name="genre">Tür adı veya <see langword="null"/>.</param>
    /// <param name="tag">Etiket adı veya <see langword="null"/>.</param>
    /// <param name="page">1'den başlayan sayfa numarası.</param>
    /// <param name="cancellationToken">İptal.</param>
    public async Task<LibraryItemsPage> GetLibraryPageAsync(Guid libraryId, string? genre, string? tag, int page, CancellationToken cancellationToken)
    {
        var items = (await access.ItemsAsync(cancellationToken)).Where(item => item.LibraryId == libraryId && item.ParentId == null);
        if (!string.IsNullOrWhiteSpace(genre))
        {
            var key = NamedEntity.Normalize(genre);
            items = items.Where(item => item.Genres.Any(g => g.NormalizedName == key));
        }

        if (!string.IsNullOrWhiteSpace(tag))
        {
            var key = NamedEntity.Normalize(tag);
            items = items.Where(item => item.Tags.Any(t => t.NormalizedName == key));
        }

        var total = await items.CountAsync(cancellationToken);
        var pageCount = Math.Max(1, (total + LibraryPageSize - 1) / LibraryPageSize);
        page = Math.Clamp(page, 1, pageCount);
        var ids = await items.OrderBy(item => item.SortTitle).ThenBy(item => item.Id)
            .Skip((page - 1) * LibraryPageSize).Take(LibraryPageSize)
            .Select(item => item.Id)
            .ToListAsync(cancellationToken);
        var cards = (await ToCards(db.MediaItems.AsNoTracking().Where(item => ids.Contains(item.Id))).ToListAsync(cancellationToken))
            .ToDictionary(card => card.Id);
        return new LibraryItemsPage(ids.Select(id => cards[id]).ToList(), total, page, pageCount);
    }

    /// <summary>Kütüphanede kullanıcının görebildiği ana içeriklerin türleri ve etiketleri (filtre seçenekleri), Türkçe sırayla.</summary>
    public async Task<LibraryFilters> GetLibraryFiltersAsync(Guid libraryId, CancellationToken cancellationToken)
    {
        var items = (await access.ItemsAsync(cancellationToken)).Where(item => item.LibraryId == libraryId && item.ParentId == null);
        var genres = await items.SelectMany(item => item.Genres).Select(g => g.Name).Distinct().OrderBy(name => name).ToListAsync(cancellationToken);
        var tags = await items.SelectMany(item => item.Tags).Select(t => t.Name).Distinct().OrderBy(name => name).ToListAsync(cancellationToken);
        return new LibraryFilters(genres, tags);
    }

    /// <summary>
    /// Kişi sayfası (İB 6.5c): görevlerine göre içerikler; bölümdeki görev dizisi olarak gösterilir. Kullanıcının görebildiği hiçbir
    /// içerikte yoksa kişi "yok" sayılır (adı sızmaz).
    /// </summary>
    public async Task<PersonDetails?> GetPersonAsync(Guid personId, CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        var credits = await (
                from link in db.MediaPeople.AsNoTracking()
                where link.PersonId == personId
                join item in items on link.MediaItemId equals item.Id
                select new { link.Role, link.CharacterName, ItemId = item.SeriesId ?? item.Id, link.SortOrder })
            .ToListAsync(cancellationToken);
        if (credits.Count == 0)
        {
            return null;
        }

        var name = await db.People.AsNoTracking().Where(p => p.Id == personId).Select(p => p.Name).SingleAsync(cancellationToken);
        var ids = credits.Select(c => c.ItemId).Distinct().ToList();
        var cards = (await ToCards(items.Where(item => ids.Contains(item.Id))).ToListAsync(cancellationToken)).ToDictionary(card => card.Id);
        var groups = credits
            .Where(credit => cards.ContainsKey(credit.ItemId))
            .GroupBy(credit => credit.Role)
            .OrderBy(group => group.Key)
            .Select(group => new PersonCreditGroup(
                group.Key,
                group.GroupBy(credit => credit.ItemId)
                    .Select(byItem => new PersonCreditCard(cards[byItem.Key], byItem.Select(c => c.CharacterName).FirstOrDefault(c => c is not null)))
                    .OrderByDescending(credit => credit.Card.Year ?? 0).ThenBy(credit => credit.Card.Title, StringComparer.CurrentCulture)
                    .ToList()))
            .ToList();
        return new PersonDetails(personId, name, groups);
    }

    /// <summary>Kullanıcının en az bir içeriğini görebildiği koleksiyonlar, Türkçe ad sırasıyla (P0 "Collections").</summary>
    public async Task<IReadOnlyList<CollectionSummary>> GetCollectionsAsync(CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        var members = await (
                from link in db.CollectionItems.AsNoTracking()
                join item in items on link.MediaItemId equals item.Id
                select new { link.CollectionId, link.MediaItemId, link.SortOrder })
            .ToListAsync(cancellationToken);
        var collectionIds = members.Select(m => m.CollectionId).Distinct().ToList();
        var names = await db.Collections.AsNoTracking().Where(c => collectionIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var rows = members
            .GroupBy(m => m.CollectionId)
            .Select(g => new { Id = g.Key, Name = names[g.Key], Count = g.Count(), First = g.OrderBy(m => m.SortOrder).First().MediaItemId })
            .OrderBy(r => r.Name, StringComparer.Create(CultureInfo.CurrentCulture, CompareOptions.IgnoreCase))
            .ToList();
        var firstIds = rows.Select(r => r.First).ToList();
        var covers = (await ToCards(items.Where(item => firstIds.Contains(item.Id))).ToListAsync(cancellationToken)).ToDictionary(card => card.Id);
        return rows.Select(r => new CollectionSummary(r.Id, r.Name, r.Count, covers.GetValueOrDefault(r.First))).ToList();
    }

    /// <summary>Koleksiyon sayfası: görülebilen içerikler sırasıyla (yıl); hiçbiri görülemiyorsa "yok".</summary>
    public async Task<CollectionDetails?> GetCollectionAsync(Guid collectionId, CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        var order = await db.CollectionItems.AsNoTracking()
            .Where(link => link.CollectionId == collectionId)
            .ToDictionaryAsync(link => link.MediaItemId, link => link.SortOrder, cancellationToken);
        var ids = order.Keys.ToList();
        var cards = await ToCards(items.Where(item => ids.Contains(item.Id))).ToListAsync(cancellationToken);
        if (cards.Count == 0)
        {
            return null;
        }

        var name = await db.Collections.AsNoTracking().Where(c => c.Id == collectionId).Select(c => c.Name).SingleAsync(cancellationToken);
        return new CollectionDetails(collectionId, name, cards.OrderBy(card => order[card.Id]).ThenBy(card => card.Title, StringComparer.CurrentCulture).ToList());
    }

    /// <summary>Kütüphaneye en son eklenen öğeler (ana sayfa şeritleri). Dizi en son eklenen bölümünün tarihiyle sıralanır.</summary>
    public async Task<IReadOnlyList<MediaCard>> GetRecentlyAddedAsync(Guid libraryId, int take, CancellationToken cancellationToken) =>
        await ToCards((await access.ItemsAsync(cancellationToken))
                .Where(item => item.LibraryId == libraryId && item.ParentId == null)
                .OrderByDescending(item => item.Kind == MediaItemKind.Series
                    ? db.MediaItems.Where(e => e.SeriesId == item.Id && e.Kind == MediaItemKind.Episode).Max(e => (DateTime?)e.DateAdded) ?? item.DateAdded
                    : item.DateAdded)
                .ThenBy(item => item.SortTitle)
                .Take(take))
            .ToListAsync(cancellationToken);

    /// <summary>Verilen öğelerin kartları (erişim filtresinden geçer; sıra korunmaz).</summary>
    public async Task<IReadOnlyList<MediaCard>> GetCardsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0
            ? []
            : await ToCards((await access.ItemsAsync(cancellationToken)).Where(item => ids.Contains(item.Id))).ToListAsync(cancellationToken);

    /// <summary>
    /// Kart projeksiyonu: görsel sürümleri ve çevrimdışı durumu (çevrimiçi klasörde mevcut dosyası yok). Dizinin
    /// çevrimdışı durumu bölümlerin dosyalarından gelir.
    /// </summary>
    private IQueryable<MediaCard> ToCards(IQueryable<MediaItem> items) =>
        items
            .Select(item => new MediaCard(
                item.Id,
                item.Title,
                item.Year,
                item.Kind,
                db.Artworks.Where(a => a.MediaItemId == item.Id && a.Type == ArtworkType.Poster).Select(a => (int?)a.Version).FirstOrDefault(),
                db.Artworks.Where(a => a.MediaItemId == item.Id && a.Type == ArtworkType.Thumb).Select(a => (int?)a.Version).FirstOrDefault(),
                item.Kind == MediaItemKind.Series
                    ? !db.MediaItems.Any(e => e.SeriesId == item.Id && e.Files.Any(file => file.State == MediaFileState.Present
                        && db.LibraryFolders.Any(folder => folder.Id == file.LibraryFolderId && folder.Status == SourceStatus.Online)))
                    : !item.Files.Any(file => file.State == MediaFileState.Present
                        && db.LibraryFolders.Any(folder => folder.Id == file.LibraryFolderId && folder.Status == SourceStatus.Online))));

    public async Task<MediaDetails?> GetItemAsync(Guid itemId, CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        var item = await items
            .Include(i => i.Files).ThenInclude(f => f.Streams)
            .Include(i => i.Files).ThenInclude(f => f.Chapters)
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
        var segments = (await db.MediaSegments.AsNoTracking()
                .Where(s => fileIds.Contains(s.MediaFileId))
                .ToListAsync(cancellationToken))
            .ToLookup(s => s.MediaFileId);
        var subtitles = (await db.ExternalSubtitles.AsNoTracking()
                .Where(s => fileIds.Contains(s.MediaFileId))
                .ToListAsync(cancellationToken))
            .ToLookup(s => s.MediaFileId);
        var parentTitle = item.ParentId is { } parentId
            ? await items.Where(p => p.Id == parentId).Select(p => p.Title).SingleOrDefaultAsync(cancellationToken)
            : null;
        var seriesTitle = item.SeriesId is { } seriesId
            ? await items.Where(s => s.Id == seriesId).Select(s => s.Title).SingleOrDefaultAsync(cancellationToken)
            : null;
        var seasonNumber = item.Kind switch
        {
            MediaItemKind.Season => item.IndexNumber,
            MediaItemKind.Episode => await db.MediaItems.Where(s => s.Id == item.ParentId).Select(s => s.IndexNumber).SingleOrDefaultAsync(cancellationToken),
            _ => null,
        };
        var extras = await items
            .Where(extra => extra.ParentId == itemId && extra.ExtraType != null)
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
                    .Select(s => new StreamDetails(s.Type, s.Codec, s.Language, s.Title, s.Width, s.Height, s.BitDepth, s.HdrFormat, s.Channels, s.IsDefault, s.IsForced, s.IsImageSubtitle, s.StreamIndex))
                    .ToList(),
                f.VersionLabel,
                f.PartNumber,
                subtitles[f.Id]
                    .OrderBy(s => s.RelativePath, StringComparer.OrdinalIgnoreCase)
                    .Select(s => new ExternalSubtitleDetails(s.RelativePath, s.Format, s.Language, s.IsForced, s.IsDefault, s.IsHearingImpaired, s.Id))
                    .ToList(),
                f.Chapters.OrderBy(c => c.StartTicks).Select(c => new ChapterDetails(c.Start, c.Title)).ToList(),
                segments[f.Id].OrderBy(s => s.StartTicks).Select(s => new SegmentDetails(s.Type, s.Start, s.End)).ToList()))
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
            extras,
            item.SeriesId,
            seriesTitle,
            seasonNumber,
            item.IndexNumber,
            item.IndexNumberEnd,
            item.PremiereDate,
            await MetadataAsync(item.Id, cancellationToken));
    }

    /// <summary>
    /// Dizi sayfası (İB 6.4a): sezonlar, seçilen sezonun bölümleri (kullanıcının izleme durumuyla) ve ekstralar. Erişilemeyen dizi
    /// "yok" sayılır; sezon ve bölümler de erişim filtresinden geçer.
    /// </summary>
    /// <param name="seriesId">Dizi.</param>
    /// <param name="seasonNumber">İstenen sezon; yoksa veya bulunamazsa ilk normal sezon (özel bölümler en sonda).</param>
    /// <param name="cancellationToken">İptal.</param>
    public async Task<SeriesDetails?> GetSeriesAsync(Guid seriesId, int? seasonNumber, CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        var series = await items.Where(i => i.Id == seriesId && i.Kind == MediaItemKind.Series)
            .Select(i => new { i.Id, i.LibraryId, i.Title, i.Year })
            .SingleOrDefaultAsync(cancellationToken);
        if (series is null)
        {
            return null;
        }

        var library = await db.MediaLibraries.AsNoTracking().Where(l => l.Id == series.LibraryId).Select(l => l.Name).SingleAsync(cancellationToken);
        var card = await ToCards(items.Where(i => i.Id == seriesId)).SingleAsync(cancellationToken);
        var backdrop = await db.Artworks.AsNoTracking()
            .Where(a => a.MediaItemId == seriesId && a.Type == ArtworkType.Backdrop)
            .Select(a => (int?)a.Version)
            .FirstOrDefaultAsync(cancellationToken);

        var seasons = (await items
                .Where(i => i.ParentId == seriesId && i.Kind == MediaItemKind.Season)
                .Select(i => new SeasonSummary(i.Id, i.IndexNumber ?? 0, items.Count(e => e.ParentId == i.Id && e.Kind == MediaItemKind.Episode)))
                .ToListAsync(cancellationToken))
            .Where(season => season.EpisodeCount > 0)
            .OrderBy(season => season.Number == Season.Specials ? int.MaxValue : season.Number)
            .ToList();
        var selected = seasons.FirstOrDefault(season => season.Number == seasonNumber) ?? seasons.FirstOrDefault();

        IReadOnlyList<EpisodeSummary> episodes = [];
        if (selected is not null)
        {
            var userId = (await access.GetContextAsync(cancellationToken)).UserId;
            var rows = await items
                .Where(e => e.ParentId == selected.Id && e.Kind == MediaItemKind.Episode)
                .Select(e => new
                {
                    e.Id,
                    e.IndexNumber,
                    e.IndexNumberEnd,
                    e.PremiereDate,
                    e.Title,
                    DurationTicks = e.Files.Where(f => f.State == MediaFileState.Present).Select(f => f.DurationTicks).FirstOrDefault(),
                    Thumb = db.Artworks.Where(a => a.MediaItemId == e.Id && a.Type == ArtworkType.Thumb).Select(a => (int?)a.Version).FirstOrDefault(),
                    IsAvailable = e.Files.Any(file => file.State == MediaFileState.Present
                        && db.LibraryFolders.Any(folder => folder.Id == file.LibraryFolderId && folder.Status == SourceStatus.Online)),
                    Data = db.UserItemData.Where(d => d.UserId == userId && d.MediaItemId == e.Id)
                        .Select(d => new { d.IsPlayed, d.PositionTicks }).FirstOrDefault(),
                })
                .ToListAsync(cancellationToken);
            episodes = rows
                .OrderBy(e => e.IndexNumber ?? int.MaxValue).ThenBy(e => e.PremiereDate)
                .Select(e => new EpisodeSummary(
                    e.Id,
                    e.IndexNumber,
                    e.IndexNumberEnd,
                    e.PremiereDate,
                    e.Title,
                    e.DurationTicks is { } ticks ? TimeSpan.FromTicks(ticks) : null,
                    e.Thumb,
                    e.IsAvailable,
                    e.Data?.IsPlayed ?? false,
                    e.Data is { PositionTicks: > 0 } data && e.DurationTicks is > 0
                        ? (int)Math.Clamp(100 * data.PositionTicks / e.DurationTicks.Value, 1, 99)
                        : null))
                .ToList();
        }

        var viewerId = (await access.GetContextAsync(cancellationToken)).UserId;
        var playedCount = await db.UserItemData
            .CountAsync(d => d.UserId == viewerId && d.IsPlayed && items.Any(e => e.Id == d.MediaItemId && e.SeriesId == seriesId && e.Kind == MediaItemKind.Episode), cancellationToken);

        var extras = await items
            .Where(extra => extra.ParentId == seriesId && extra.ExtraType != null)
            .OrderBy(extra => extra.ExtraType).ThenBy(extra => extra.SortTitle)
            .Select(extra => new ExtraCard(
                extra.Id,
                extra.Title,
                extra.ExtraType ?? ExtraType.Other,
                db.Artworks.Where(a => a.MediaItemId == extra.Id && a.Type == ArtworkType.Thumb).Select(a => (int?)a.Version).FirstOrDefault(),
                !extra.Files.Any(file => file.State == MediaFileState.Present
                    && db.LibraryFolders.Any(folder => folder.Id == file.LibraryFolderId && folder.Status == SourceStatus.Online))))
            .ToListAsync(cancellationToken);

        return new SeriesDetails(
            series.Id, series.LibraryId, library, series.Title, series.Year, card.PosterVersion, backdrop, card.ThumbVersion,
            seasons, selected, episodes, extras, playedCount, await MetadataAsync(seriesId, cancellationToken));
    }

    /// <summary>Öğenin yerel metadata'sı; türler ve etiketler Türkçe sırayla, kişiler sırasıyla.</summary>
    private async Task<ItemMetadata> MetadataAsync(Guid itemId, CancellationToken cancellationToken)
    {
        var item = await db.MediaItems.AsNoTracking()
            .Where(i => i.Id == itemId)
            .Select(i => new { i.OriginalTitle, i.Overview, i.PersonalRating, i.OriginalLanguage, Countries = i.Countries.Select(c => c.Code).ToList() })
            .SingleAsync(cancellationToken);
        var genres = await db.MediaItems.Where(i => i.Id == itemId).SelectMany(i => i.Genres).OrderBy(g => g.Name).Select(g => g.Name).ToListAsync(cancellationToken);
        var tags = await db.MediaItems.Where(i => i.Id == itemId).SelectMany(i => i.Tags).OrderBy(t => t.Name).Select(t => t.Name).ToListAsync(cancellationToken);
        var people = await (
                from link in db.MediaPeople.AsNoTracking()
                where link.MediaItemId == itemId
                join person in db.People on link.PersonId equals person.Id
                orderby link.SortOrder
                select new PersonCredit(person.Id, person.Name, link.Role, link.CharacterName))
            .ToListAsync(cancellationToken);
        var collections = await (
                from link in db.CollectionItems.AsNoTracking()
                where link.MediaItemId == itemId
                join collection in db.Collections on link.CollectionId equals collection.Id
                orderby collection.Name
                select new CollectionLink(collection.Id, collection.Name))
            .ToListAsync(cancellationToken);

        return new ItemMetadata(item.OriginalTitle, item.Overview, item.PersonalRating, item.OriginalLanguage, genres, tags, item.Countries, people, collections);
    }
}
