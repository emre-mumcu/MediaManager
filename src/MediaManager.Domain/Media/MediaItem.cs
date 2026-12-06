using MediaManager.Domain.Common;
using MediaManager.Domain.Metadata;

namespace MediaManager.Domain.Media;

/// <summary>Medya öğesi türü (TPH discriminator). Değerler veritabanında saklandığı için değiştirilmez.</summary>
public enum MediaItemKind
{
    Movie = 1,
    Series = 2,
    Season = 3,
    Episode = 4,
    Video = 5,
    Photo = 6,
}

/// <summary>
/// Bütün medya öğelerinin ortak tabanı (ADR-0011: tek TPH tablosu): <see cref="Movie"/>, <see cref="Series"/>, <see cref="Season"/>,
/// <see cref="Episode"/>, <see cref="Video"/>, <see cref="Photo"/>.
/// </summary>
public abstract class MediaItem
{
    public const int MaxTitleLength = 500;

    private static readonly string[] LeadingArticles = ["The ", "A ", "An "];

    /// <summary>Açıklamanın en fazla uzunluğu.</summary>
    public const int MaxOverviewLength = 10_000;

    private readonly List<MediaFile> _files = [];
    private readonly List<Genre> _genres = [];
    private readonly List<Tag> _tags = [];
    private readonly List<MediaPerson> _people = [];
    private readonly List<ItemCountry> _countries = [];

    protected MediaItem()
    {
        Title = string.Empty;
        SortTitle = string.Empty;
    }

    protected MediaItem(MediaItemKind kind, Guid libraryId, string title, int? year, DateTime nowUtc)
        : this()
    {
        Id = Guid.CreateVersion7();
        Kind = kind;
        LibraryId = libraryId;
        DateAdded = nowUtc;
        DateModified = nowUtc;
        SetTitle(title);
        SetYear(year);
    }

    public Guid Id { get; private set; }

    public MediaItemKind Kind { get; private set; }

    public Guid LibraryId { get; private set; }

    public string Title { get; private set; }

    /// <summary>Sıralama başlığı; veritabanında Türkçe <c>MM_TR</c> collation'ı ile sıralanır.</summary>
    public string SortTitle { get; private set; }

    public int? Year { get; private set; }

    public DateTime DateAdded { get; private set; }

    public DateTime DateModified { get; private set; }

    /// <summary>
    /// Üst öğe (Database-Design §3.3): sezon → dizi, bölüm → sezon, ekstra → film veya dizi. Ana içerikte <see langword="null"/>.
    /// </summary>
    public Guid? ParentId { get; private set; }

    /// <summary>Sezon ve bölümün dizisi (denormalize; dizi sorguları ve ebeveyn kontrolü için).</summary>
    public Guid? SeriesId { get; private set; }

    /// <summary>Sezon numarası (0 = özel bölümler) veya bölüm numarası.</summary>
    public int? IndexNumber { get; private set; }

    /// <summary>Çok bölümlü dosyada son bölüm (<c>S01E01-E03</c> → 3).</summary>
    public int? IndexNumberEnd { get; private set; }

    /// <summary>Yayın tarihi (yayın tarihli bölümler; ileride NFO).</summary>
    public DateOnly? PremiereDate { get; private set; }

    /// <summary>Ekstra türü; ana içerikte <see langword="null"/>. Ekstralar ana listelerde gösterilmez.</summary>
    public ExtraType? ExtraType { get; private set; }

    /// <summary>Movies veya TV Shows kütüphanesinde dosya adından tanınamadı; "eşleşmemiş içerik" sayfasında listelenir (P0 §6).</summary>
    public bool IsUnmatched { get; private set; }

    /// <summary>Yaş sınırı (ebeveyn kontrolü); <see langword="null"/> ise kütüphanenin varsayılanı geçerlidir (Database-Design §3.3).</summary>
    public Guid? ContentRatingId { get; private set; }

    /// <summary>Optimistic concurrency token.</summary>
    public int Version { get; private set; }

    public IReadOnlyCollection<MediaFile> Files => _files;

    /// <summary>Orijinal başlık (yabancı yapımın kendi dilindeki adı).</summary>
    public string? OriginalTitle { get; private set; }

    /// <summary>Açıklama (konu özeti).</summary>
    public string? Overview { get; private set; }

    /// <summary>Kişisel puan, 1–10 (yönetici atar; NFO <c>userrating</c>).</summary>
    public int? PersonalRating { get; private set; }

    /// <summary>Orijinal dil: ISO 639-2/B kodu (ADR-0033).</summary>
    public string? OriginalLanguage { get; private set; }

    /// <summary>Kullanıcının kilitlediği alanlar; yerel kaynaklardan yeniden okumada ezilmez (P0 §6).</summary>
    public MetadataField LockedFields { get; private set; }

    /// <summary>Son birleştirmede kullanılan NFO dosyasının değişiklik zamanı; NFO yoksa <see langword="null"/>.</summary>
    public DateTime? NfoModifiedAt { get; private set; }

    /// <summary>Son yerel metadata birleştirmesi; hiç birleştirilmemiş (6.5 öncesi) öğede <see langword="null"/>.</summary>
    public DateTime? MetadataRefreshedAt { get; private set; }

    public IReadOnlyCollection<Genre> Genres => _genres;

    public IReadOnlyCollection<Tag> Tags => _tags;

    public IReadOnlyCollection<MediaPerson> People => _people;

    public IReadOnlyCollection<ItemCountry> Countries => _countries;

    public bool IsLocked(MetadataField field) => (LockedFields & field) == field && field != MetadataField.None;

    public void SetLockedFields(MetadataField fields, DateTime nowUtc)
    {
        LockedFields = fields;
        Touch(nowUtc);
    }

    /// <summary>Başlık ve isteğe bağlı sıralama başlığı (verilmezse başlıktan türetilir).</summary>
    public void Rename(string title, string? sortTitle, DateTime nowUtc)
    {
        SetTitle(title);
        if (sortTitle?.Trim() is { Length: > 0 } custom)
        {
            SortTitle = custom.Length > MaxTitleLength ? custom[..MaxTitleLength] : custom;
        }

        Touch(nowUtc);
    }

    public void SetOriginalTitle(string? originalTitle, DateTime nowUtc)
    {
        OriginalTitle = Limit(originalTitle, MaxTitleLength);
        Touch(nowUtc);
    }

    public void SetOverview(string? overview, DateTime nowUtc)
    {
        OverviewLimitCheck(overview);
        Overview = string.IsNullOrWhiteSpace(overview) ? null : overview.Trim();
        Touch(nowUtc);
    }

    public void ChangeYear(int? year, DateTime nowUtc)
    {
        SetYear(year);
        Touch(nowUtc);
    }

    public void SetPremiereDate(DateOnly? premiereDate, DateTime nowUtc)
    {
        PremiereDate = premiereDate;
        Touch(nowUtc);
    }

    public void SetPersonalRating(int? rating, DateTime nowUtc)
    {
        if (rating is < 1 or > 10)
        {
            throw new DomainException("Kişisel puan 1–10 arasında olmalıdır.");
        }

        PersonalRating = rating;
        Touch(nowUtc);
    }

    public void SetOriginalLanguage(string? language, DateTime nowUtc)
    {
        if (language is not null && (language.Length != 3 || !language.All(char.IsAsciiLetterLower)))
        {
            throw new DomainException("Dil üç harfli küçük ISO 639-2 kodu olmalıdır.");
        }

        OriginalLanguage = language;
        Touch(nowUtc);
    }

    public void SetGenres(IEnumerable<Genre> genres, DateTime nowUtc)
    {
        Replace(_genres, genres.DistinctBy(genre => genre.NormalizedName, StringComparer.Ordinal));
        Touch(nowUtc);
    }

    public void SetTags(IEnumerable<Tag> tags, DateTime nowUtc)
    {
        Replace(_tags, tags.DistinctBy(tag => tag.NormalizedName, StringComparer.Ordinal));
        Touch(nowUtc);
    }

    /// <summary>Kişileri verilen sırayla yerleştirir; aynı kişi aynı görevde bir kez yer alır.</summary>
    public void SetPeople(IEnumerable<(Person Person, PersonRole Role, string? Character)> people, DateTime nowUtc)
    {
        _people.Clear();
        var order = 0;
        foreach (var (person, role, character) in people.DistinctBy(entry => (entry.Person.Id, entry.Role)))
        {
            _people.Add(new MediaPerson(Id, person.Id, role, character, order++));
        }

        Touch(nowUtc);
    }

    public void SetCountries(IEnumerable<string> codes, DateTime nowUtc)
    {
        var wanted = codes.Distinct(StringComparer.Ordinal).Select(code => new ItemCountry(code)).ToList();
        if (!wanted.Select(c => c.Code).ToHashSet(StringComparer.Ordinal).SetEquals(_countries.Select(c => c.Code)))
        {
            _countries.Clear();
            _countries.AddRange(wanted);
        }

        Touch(nowUtc);
    }

    /// <summary>Birleştirme tamamlandı: kullanılan NFO'nun zamanı (yoksa <see langword="null"/>) ve birleştirme zamanı.</summary>
    public void MarkMetadataRefreshed(DateTime? nfoModifiedAtUtc, DateTime nowUtc)
    {
        NfoModifiedAt = nfoModifiedAtUtc;
        MetadataRefreshedAt = nowUtc;
    }

    /// <summary>Zaman çizelgesi anahtarı (fotoğraf ve galeri videosu; yerel saat, ADR-0010).</summary>
    public DateTime? DateTaken { get; private set; }

    /// <summary>Çekim zamanını (yerel saat) belirler.</summary>
    public void SetDateTaken(DateTime? localTime)
    {
        DateTaken = localTime is { } value ? DateTime.SpecifyKind(value, DateTimeKind.Unspecified) : null;
    }

    /// <summary>Öğenin yaş sınırını belirler; <see langword="null"/> kütüphane varsayılanına döner.</summary>
    public void SetContentRating(Guid? contentRatingId, DateTime nowUtc)
    {
        ContentRatingId = contentRatingId;
        DateModified = nowUtc;
    }

    public MediaFile AddFile(Guid libraryFolderId, string relativePath, long sizeBytes, DateTime modifiedAtUtc)
    {
        if (Kind is MediaItemKind.Series or MediaItemKind.Season)
        {
            throw new DomainException("Dizi ve sezonun dosyası olmaz; dosyalar bölümlere aittir.");
        }

        var file = new MediaFile(Id, libraryFolderId, relativePath, sizeBytes, modifiedAtUtc);
        _files.Add(file);
        return file;
    }

    /// <summary>Öğeyi bir film veya dizinin ekstrası yapar.</summary>
    public void MarkAsExtra(Guid parentId, ExtraType extraType, DateTime nowUtc)
    {
        if (parentId == Id)
        {
            throw new DomainException("Öğe kendi ekstrası olamaz.");
        }

        ParentId = parentId;
        ExtraType = extraType;
        Touch(nowUtc);
    }

    public void SetUnmatched(bool unmatched, DateTime nowUtc)
    {
        IsUnmatched = unmatched;
        Touch(nowUtc);
    }

    /// <summary>Sıralama başlığını üretir: baştaki İngilizce tanımlıklar ("The", "A", "An") atılır.</summary>
    public static string ToSortTitle(string title)
    {
        var trimmed = title.Trim();
        foreach (var article in LeadingArticles)
        {
            if (trimmed.Length > article.Length && trimmed.StartsWith(article, StringComparison.OrdinalIgnoreCase))
            {
                return trimmed[article.Length..].TrimStart();
            }
        }

        return trimmed;
    }

    private static string? Limit(string? value, int maxLength) =>
        value?.Trim() is { Length: > 0 } trimmed ? trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed : null;

    private static void OverviewLimitCheck(string? overview)
    {
        if (overview is { Length: > MaxOverviewLength })
        {
            throw new DomainException($"Açıklama en fazla {MaxOverviewLength} karakter olabilir.");
        }
    }

    /// <summary>Listeyi yeni içerikle değiştirir; içerik aynıysa dokunmaz (EF gereksiz silme/ekleme yapmasın).</summary>
    private static void Replace<T>(List<T> list, IEnumerable<T> items)
        where T : NamedEntity
    {
        var wanted = items.ToList();
        if (wanted.Select(item => item.Id).Order().SequenceEqual(list.Select(item => item.Id).Order()))
        {
            return;
        }

        list.Clear();
        list.AddRange(wanted);
    }

    protected void Touch(DateTime nowUtc)
    {
        DateModified = nowUtc;
        Version++;
    }

    /// <summary>Sezon ve bölümün dizi içindeki yeri.</summary>
    protected void PlaceInSeries(Guid seriesId, Guid parentId, int? indexNumber, int? indexNumberEnd = null, DateOnly? premiereDate = null)
    {
        if (indexNumber is < 0 || (indexNumberEnd is not null && (indexNumber is null || indexNumberEnd < indexNumber)))
        {
            throw new DomainException($"Geçersiz sezon veya bölüm numarası: {indexNumber}–{indexNumberEnd}");
        }

        SeriesId = seriesId;
        ParentId = parentId;
        IndexNumber = indexNumber;
        IndexNumberEnd = indexNumberEnd;
        PremiereDate = premiereDate;
    }

    private void SetTitle(string title)
    {
        var trimmed = title?.Trim() ?? string.Empty;

        // Sezon ve bölümün adı bilinmeyebilir; arayüz yerine "Sezon 1" / "Bölüm 2" gösterir (metin koda gömülmez).
        var minimum = Kind is MediaItemKind.Season or MediaItemKind.Episode ? 0 : 1;
        if (trimmed.Length < minimum || trimmed.Length > MaxTitleLength)
        {
            throw new DomainException($"Başlık {minimum}–{MaxTitleLength} karakter olmalıdır.");
        }

        Title = trimmed;
        SortTitle = ToSortTitle(trimmed);
    }

    private void SetYear(int? year)
    {
        if (year is < 1880 or > 2200)
        {
            throw new DomainException($"Geçersiz yıl: {year}");
        }

        Year = year;
    }
}

/// <summary>Film. Birden fazla dosyası (sürüm/parça) olabilir.</summary>
public sealed class Movie : MediaItem
{
    private Movie()
    {
    }

    public Movie(Guid libraryId, string title, int? year, DateTime nowUtc)
        : base(MediaItemKind.Movie, libraryId, title, year, nowUtc)
    {
    }
}

/// <summary>Kişisel video veya tanınamayan (eşleşmemiş) video dosyası.</summary>
public sealed class Video : MediaItem
{
    private Video()
    {
    }

    public Video(Guid libraryId, string title, DateTime nowUtc)
        : base(MediaItemKind.Video, libraryId, title, year: null, nowUtc)
    {
    }
}

/// <summary>Dizi. Dosyası olmaz; sezonları ve ekstraları vardır.</summary>
public sealed class Series : MediaItem
{
    private Series()
    {
    }

    public Series(Guid libraryId, string title, int? year, DateTime nowUtc)
        : base(MediaItemKind.Series, libraryId, title, year, nowUtc)
    {
    }
}

/// <summary>Sezon (<see cref="MediaItem.IndexNumber"/> = sezon numarası, 0 = özel bölümler). Dosyası olmaz.</summary>
public sealed class Season : MediaItem
{
    public const int Specials = 0;

    private Season()
    {
    }

    public Season(Guid libraryId, Guid seriesId, int seasonNumber, DateTime nowUtc)
        : base(MediaItemKind.Season, libraryId, string.Empty, year: null, nowUtc) =>
        PlaceInSeries(seriesId, seriesId, seasonNumber);
}

/// <summary>
/// Bölüm. Numarası (<see cref="MediaItem.IndexNumber"/>, çok bölümlü dosyada <see cref="MediaItem.IndexNumberEnd"/>) veya yayın
/// tarihi (<see cref="MediaItem.PremiereDate"/>) olur. Aynı bölümün birden çok dosyası olabilir.
/// </summary>
public sealed class Episode : MediaItem
{
    private Episode()
    {
    }

    public Episode(
        Guid libraryId, Guid seriesId, Guid seasonId, int? episodeNumber, int? episodeNumberEnd, DateOnly? airDate, string? title, DateTime nowUtc)
        : base(MediaItemKind.Episode, libraryId, title ?? string.Empty, year: null, nowUtc)
    {
        if (episodeNumber is null && airDate is null)
        {
            throw new DomainException("Bölümün numarası veya yayın tarihi olmalıdır.");
        }

        PlaceInSeries(seriesId, seasonId, episodeNumber, episodeNumberEnd, airDate);
    }
}

/// <summary>Fotoğraf (Photos kütüphanesi). Tek dosyası ve 1:1 <c>PhotoMetadata</c> kaydı olur (P0 §6A).</summary>
public sealed class Photo : MediaItem
{
    private Photo()
    {
    }

    public Photo(Guid libraryId, string title, DateTime nowUtc)
        : base(MediaItemKind.Photo, libraryId, title, year: null, nowUtc)
    {
    }
}
