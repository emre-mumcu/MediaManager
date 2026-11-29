using MediaManager.Domain.Common;

namespace MediaManager.Domain.Artworks;

/// <summary>Görsel türü. Değerler veritabanında saklandığı için değiştirilmez.</summary>
public enum ArtworkType
{
    Poster = 1,
    Backdrop = 2,
    Thumb = 3,
}

/// <summary>Görselin kaynağı (P0 §6 öncelik sırası). Değerler veritabanında saklandığı için değiştirilmez.</summary>
public enum ArtworkSource
{
    User = 1,
    LocalFile = 2,
    Embedded = 3,
    VideoFrame = 4,
    PhotoFile = 5,
}

/// <summary>
/// Bir medya öğesinin aktif görseli. Her öğede her türden tek görsel vardır. Üretilen dosya uygulamanın
/// cache dizinindedir; medya klasörlerine yazılmaz (CLAUDE.md §5).
/// </summary>
public sealed class Artwork
{
    public const int MaxCachePathLength = 300;

    private Artwork()
    {
        CachePath = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid MediaItemId { get; private set; }

    public ArtworkType Type { get; private set; }

    public ArtworkSource Source { get; private set; }

    /// <summary>Görsel bir video karesinden üretildiyse karenin zamanı.</summary>
    public long? FrameTimeTicks { get; private set; }

    /// <summary>Cache dizinine göreli yol.</summary>
    public string CachePath { get; private set; }

    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>ETag ve URL'deki <c>?v=</c> değeri; görsel her değiştiğinde artar.</summary>
    public int Version { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public static Artwork Create(
        Guid mediaItemId,
        ArtworkType type,
        ArtworkSource source,
        string cachePath,
        int width,
        int height,
        DateTime nowUtc,
        TimeSpan? frameTime = null)
    {
        var artwork = new Artwork
        {
            Id = Guid.CreateVersion7(),
            MediaItemId = mediaItemId,
            Type = type,
            Version = 1,
        };
        artwork.Set(source, cachePath, width, height, nowUtc, frameTime);
        return artwork;
    }

    /// <summary>Görseli yenisiyle değiştirir; sürüm artar (tarayıcı önbelleği geçersiz olur).</summary>
    public void Replace(ArtworkSource source, string cachePath, int width, int height, DateTime nowUtc, TimeSpan? frameTime = null)
    {
        Set(source, cachePath, width, height, nowUtc, frameTime);
        Version++;
    }

    private void Set(ArtworkSource source, string cachePath, int width, int height, DateTime nowUtc, TimeSpan? frameTime)
    {
        if (string.IsNullOrWhiteSpace(cachePath) || cachePath.Length > MaxCachePathLength)
        {
            throw new DomainException($"Görsel yolu 1–{MaxCachePathLength} karakter olmalıdır.");
        }

        // Mutlak yol, sürücü harfi ve '..' bölümü reddedilir (Risks.md S3).
        cachePath = Media.MediaFile.ValidateRelativePath(cachePath);

        if (width <= 0 || height <= 0)
        {
            throw new DomainException("Görsel boyutları pozitif olmalıdır.");
        }

        if (source == ArtworkSource.VideoFrame && frameTime is null)
        {
            throw new DomainException("Video karesinden üretilen görselin kare zamanı zorunludur.");
        }

        Source = source;
        CachePath = cachePath;
        Width = width;
        Height = height;
        CreatedAt = nowUtc;
        FrameTimeTicks = frameTime?.Ticks;
    }
}
