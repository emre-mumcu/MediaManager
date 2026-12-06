using System.Collections.Frozen;
using System.Text.RegularExpressions;
using MediaManager.Domain.Libraries;

namespace MediaManager.Application.Scanning.Naming;

/// <summary>Ayrıştırılmış video yolunun türü.</summary>
public enum MediaPathKind
{
    Movie,
    Episode,

    /// <summary>Kişisel video (Videos kütüphanesi) veya galeri videosu (Photos kütüphanesi).</summary>
    Video,

    /// <summary>Fotoğraf (Photos kütüphanesi).</summary>
    Photo,

    /// <summary>Bir film veya diziye ait ekstra/fragman.</summary>
    Extra,

    /// <summary>Movies veya TV Shows kütüphanesinde tanınamadı; "eşleşmemiş içerik" olarak listelenir (P0 §6).</summary>
    Unmatched,

    /// <summary>Tarayıcının hiç kaydetmediği dosya (örnek dosya, sistem klasörü, gizli klasör, video olmayan dosya).</summary>
    Ignored,
}

/// <summary>Bir video dosyasının yolundan çıkarılan bilgi.</summary>
/// <param name="Kind">Tür.</param>
/// <param name="Title">Film başlığı, dizi adı, ekstra başlığı veya temizlenmiş dosya adı.</param>
/// <param name="Year">Yıl (film, dizi).</param>
/// <param name="Movie">Film ayrıntıları (sürüm, parça); yalnızca <see cref="MediaPathKind.Movie"/>.</param>
/// <param name="Episode">Bölüm ayrıntıları; yalnızca <see cref="MediaPathKind.Episode"/>.</param>
/// <param name="Extra">Ekstra ayrıntıları; yalnızca <see cref="MediaPathKind.Extra"/>.</param>
public sealed record ParsedMediaPath(
    MediaPathKind Kind,
    string Title,
    int? Year = null,
    ParsedName? Movie = null,
    ParsedEpisode? Episode = null,
    ParsedExtra? Extra = null);

/// <summary>
/// Tarayıcının giriş noktası (Architecture §6.3, adım 4; docs/Media-Naming.md): bir video dosyasının kütüphaneye göreli yolunu ve
/// kütüphane türünü alıp ne olduğunu söyler. Saf koddur; dosya sistemine veya veritabanına dokunmaz.
/// </summary>
public static partial class MediaPathParser
{
    private static readonly FrozenSet<string> IgnoredFolders = new[]
    {
        "sample", "samples", "@eadir", "#recycle", "#snapshot", "$recycle.bin", "system volume information", "lost+found", ".trash", ".trashes",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public static ParsedMediaPath Parse(string relativePath, LibraryKind libraryKind)
    {
        if (libraryKind == LibraryKind.Photos)
        {
            // Galeri (P0 §6A): fotoğraflar ve kısa videolar; albüm = klasör.
            return IsIgnored(relativePath) ? new ParsedMediaPath(MediaPathKind.Ignored, string.Empty)
                : PhotoFileExtensions.IsPhoto(relativePath) ? new ParsedMediaPath(MediaPathKind.Photo, PhotoTitle(relativePath))
                : VideoFileExtensions.IsVideo(relativePath) ? new ParsedMediaPath(MediaPathKind.Video, PhotoTitle(relativePath))
                : new ParsedMediaPath(MediaPathKind.Ignored, string.Empty);
        }

        if (!VideoFileExtensions.IsVideo(relativePath) || IsIgnored(relativePath))
        {
            return new ParsedMediaPath(MediaPathKind.Ignored, string.Empty);
        }

        if (libraryKind == LibraryKind.Videos)
        {
            return new ParsedMediaPath(MediaPathKind.Video, VideoTitle(relativePath));
        }

        if (ExtraNames.Detect(relativePath) is { } extra)
        {
            return new ParsedMediaPath(MediaPathKind.Extra, extra.Title, Extra: extra);
        }

        if (libraryKind == LibraryKind.TvShows)
        {
            return EpisodeNameParser.Parse(relativePath) is { } episode
                ? new ParsedMediaPath(MediaPathKind.Episode, episode.SeriesTitle, episode.SeriesYear, Episode: episode)
                : new ParsedMediaPath(MediaPathKind.Unmatched, VideoTitle(relativePath));
        }

        var movie = MovieNameParser.Parse(relativePath);
        return movie.Year is not null
            ? new ParsedMediaPath(MediaPathKind.Movie, movie.Title, movie.Year, Movie: movie)
            : new ParsedMediaPath(MediaPathKind.Unmatched, movie.Title);
    }

    /// <summary>
    /// Örnek dosyalar (<c>sample</c> klasörü veya <c>-sample</c> eki), NAS ve Windows sistem klasörleri ile nokta ile başlayan gizli
    /// klasörler taranmaz.
    /// </summary>
    public static bool IsIgnored(string relativePath)
    {
        var segments = relativePath.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        // "." ve ".." gizli klasör değildir; güvensiz göreli yollar domain doğrulamasında reddedilir ve tarama sorunu olarak raporlanır.
        if (segments[..^1].Any(segment => IgnoredFolders.Contains(segment)
            || (segment.StartsWith('.', StringComparison.Ordinal) && segment is not ("." or ".."))))
        {
            return true;
        }

        var fileName = Path.GetFileNameWithoutExtension(segments[^1]);
        return fileName.StartsWith('.', StringComparison.Ordinal) || SampleFile().IsMatch(fileName);
    }

    /// <summary>Galeri öğesi başlığı: uzantısız dosya adı (kameranın verdiği ad korunur).</summary>
    private static string PhotoTitle(string relativePath) => Path.GetFileNameWithoutExtension(relativePath) is { Length: > 0 } name ? name : relativePath;

    /// <summary>Kişisel video ve eşleşmemiş içerik başlığı: dosya adı, ayraçları ve sürüm etiketleri temizlenmiş.</summary>
    private static string VideoTitle(string relativePath)
    {
        var fileName = Path.GetFileNameWithoutExtension(relativePath);
        var title = NameText.Title(fileName);
        return title.Length > 0 ? title : NameText.Clean(fileName);
    }

    [GeneratedRegex(@"(?:^|[\s._-])sample$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SampleFile();
}
