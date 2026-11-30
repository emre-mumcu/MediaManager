using System.Collections.Frozen;
using System.Globalization;
using System.Text.RegularExpressions;
using MediaManager.Domain.Artworks;

namespace MediaManager.Application.Scanning.Naming;

/// <summary>NFO dosyasının kapsamı.</summary>
public enum NfoScope
{
    /// <summary><c>movie.nfo</c>: klasördeki film.</summary>
    Movie,

    /// <summary><c>tvshow.nfo</c>: dizi.</summary>
    Series,

    /// <summary><c>season.nfo</c>: sezon.</summary>
    Season,

    /// <summary><c>&lt;video adı&gt;.nfo</c>: aynı addaki video (film veya bölüm).</summary>
    Item,
}

/// <summary>Klasördeki yerel görsel.</summary>
/// <param name="Type">Görsel türü.</param>
/// <param name="VideoBaseName">Belirli bir videoya aitse onun adı (<c>Film (2010)-poster.jpg</c>); klasörün tamamına aitse <see langword="null"/>.</param>
/// <param name="Season">Sezon görseli (<c>season01-poster.jpg</c>, <c>season-specials-poster.jpg</c> → 0).</param>
public sealed record LocalArtwork(ArtworkType Type, string? VideoBaseName, int? Season);

/// <summary>NFO dosyası; <see cref="VideoBaseName"/> yalnızca <see cref="NfoScope.Item"/> için doludur.</summary>
public sealed record LocalNfo(NfoScope Scope, string? VideoBaseName);

/// <summary>
/// Yerel görseller ve NFO dosyaları (P0 §6, Kodi/Jellyfin uyumlu; docs/Media-Naming.md):
/// <list type="bullet">
/// <item>Poster: <c>poster</c>, <c>folder</c>, <c>cover</c>, <c>default</c>, <c>movie</c>, <c>show</c>.</item>
/// <item>Arka plan: <c>backdrop</c>, <c>fanart</c>, <c>background</c>, <c>art</c>.</item>
/// <item>Yatay küçük görsel: <c>thumb</c>, <c>landscape</c>.</item>
/// <item>Belirli videoya ait: <c>&lt;video adı&gt;-poster.jpg</c>; yalnızca <c>&lt;video adı&gt;.jpg</c> o videonun küçük görselidir.</item>
/// </list>
/// Logo ve banner gibi türler henüz desteklenmez ve yok sayılır.
/// </summary>
public static partial class LocalFileNames
{
    private static readonly FrozenSet<string> ImageExtensions =
        new[] { ".jpg", ".jpeg", ".png", ".webp" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<string, ArtworkType> Names = new Dictionary<string, ArtworkType>(StringComparer.OrdinalIgnoreCase)
    {
        ["poster"] = ArtworkType.Poster, ["folder"] = ArtworkType.Poster, ["cover"] = ArtworkType.Poster,
        ["default"] = ArtworkType.Poster, ["movie"] = ArtworkType.Poster, ["show"] = ArtworkType.Poster,
        ["backdrop"] = ArtworkType.Backdrop, ["fanart"] = ArtworkType.Backdrop, ["background"] = ArtworkType.Backdrop, ["art"] = ArtworkType.Backdrop,
        ["thumb"] = ArtworkType.Thumb, ["landscape"] = ArtworkType.Thumb,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    public static bool IsImage(string path) => ImageExtensions.Contains(Path.GetExtension(path));

    /// <param name="fileName">Klasördeki dosyanın adı.</param>
    /// <param name="videoBaseNames">Aynı klasördeki videoların uzantısız adları.</param>
    /// <returns>Tanınan bir yerel görsel değilse <see langword="null"/>.</returns>
    public static LocalArtwork? ClassifyImage(string fileName, IReadOnlyCollection<string> videoBaseNames)
    {
        if (!IsImage(fileName))
        {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(fileName);
        if (Names.TryGetValue(name, out var type))
        {
            return new LocalArtwork(type, null, null);
        }

        var season = SeasonImage().Match(name);
        if (season.Success)
        {
            var number = season.Groups["specials"].Success ? 0 : int.Parse(season.Groups["n"].Value, CultureInfo.InvariantCulture);
            return Names.TryGetValue(season.Groups["kind"].Value, out var seasonType) ? new LocalArtwork(seasonType, null, number) : null;
        }

        var separator = name.LastIndexOf('-', StringComparison.Ordinal);
        // Videoya özel görsel yalnızca klasörde o adda bir video varsa sayılır (season-all-poster gibi adlar yanlış bağlanmasın).
        if (separator > 0
            && Names.TryGetValue(name[(separator + 1)..], out var suffixType)
            && videoBaseNames.Contains(name[..separator], StringComparer.OrdinalIgnoreCase))
        {
            return new LocalArtwork(suffixType, name[..separator], null);
        }

        return videoBaseNames.Contains(name, StringComparer.OrdinalIgnoreCase) ? new LocalArtwork(ArtworkType.Thumb, name, null) : null;
    }

    /// <returns>NFO değilse <see langword="null"/>.</returns>
    public static LocalNfo? ClassifyNfo(string fileName)
    {
        if (!Path.GetExtension(fileName).Equals(".nfo", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(fileName);
        return name.ToUpperInvariant() switch
        {
            "MOVIE" => new LocalNfo(NfoScope.Movie, null),
            "TVSHOW" => new LocalNfo(NfoScope.Series, null),
            "SEASON" => new LocalNfo(NfoScope.Season, null),
            _ => new LocalNfo(NfoScope.Item, name),
        };
    }

    [GeneratedRegex(@"^season[\s._-]?(?:(?<n>\d{1,4})|(?<specials>specials?))-(?<kind>poster|fanart|backdrop|landscape|thumb)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeasonImage();
}
