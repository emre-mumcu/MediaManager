using MediaManager.Domain.Common;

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
/// Bütün medya öğelerinin ortak tabanı (ADR-0011: tek TPH tablosu). Phase 3'te yalnızca
/// <see cref="Movie"/> ve <see cref="Video"/> vardır; diğer türler kendi fazlarında eklenir.
/// </summary>
public abstract class MediaItem
{
    public const int MaxTitleLength = 500;

    private static readonly string[] LeadingArticles = ["The ", "A ", "An "];

    private readonly List<MediaFile> _files = [];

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

    /// <summary>Ekstranın ait olduğu film veya dizi (Database-Design §3.2); ana içerikte <see langword="null"/>.</summary>
    public Guid? ParentId { get; private set; }

    /// <summary>Ekstra türü; ana içerikte <see langword="null"/>. Ekstralar ana listelerde gösterilmez.</summary>
    public ExtraType? ExtraType { get; private set; }

    /// <summary>Movies veya TV Shows kütüphanesinde dosya adından tanınamadı; "eşleşmemiş içerik" sayfasında listelenir (P0 §6).</summary>
    public bool IsUnmatched { get; private set; }

    /// <summary>Yaş sınırı (ebeveyn kontrolü); <see langword="null"/> ise kütüphanenin varsayılanı geçerlidir (Database-Design §3.3).</summary>
    public Guid? ContentRatingId { get; private set; }

    /// <summary>Optimistic concurrency token.</summary>
    public int Version { get; private set; }

    public IReadOnlyCollection<MediaFile> Files => _files;

    /// <summary>Öğenin yaş sınırını belirler; <see langword="null"/> kütüphane varsayılanına döner.</summary>
    public void SetContentRating(Guid? contentRatingId, DateTime nowUtc)
    {
        ContentRatingId = contentRatingId;
        DateModified = nowUtc;
    }

    public MediaFile AddFile(Guid libraryFolderId, string relativePath, long sizeBytes, DateTime modifiedAtUtc)
    {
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

    protected void Touch(DateTime nowUtc)
    {
        DateModified = nowUtc;
        Version++;
    }

    private void SetTitle(string title)
    {
        var trimmed = title?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxTitleLength)
        {
            throw new DomainException($"Başlık 1–{MaxTitleLength} karakter olmalıdır.");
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
