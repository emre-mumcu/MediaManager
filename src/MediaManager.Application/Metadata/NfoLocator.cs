using MediaManager.Domain.Media;

namespace MediaManager.Application.Metadata;

/// <summary>
/// Öğenin NFO dosyasının yeri (Kodi/Jellyfin düzeni; docs/Media-Naming.md). Yol, öğenin bir dosyasının kütüphane klasörüne göreli
/// yolundan türetilir; aynı klasörde kalır.
/// <list type="bullet">
/// <item>Film: <c>Film (2010)\Film (2010).nfo</c>, yoksa <c>Film (2010)\movie.nfo</c> (kökte <c>movie.nfo</c> kullanılmaz).</item>
/// <item>Bölüm ve video: <c>…\Dosya.nfo</c>.</item>
/// <item>Dizi: dizi klasöründe <c>tvshow.nfo</c> (bölüm yolunun ilk klasörü).</item>
/// <item>Sezon: sezon klasöründe <c>season.nfo</c> (bölüm dizi klasörünün bir alt klasöründeyse).</item>
/// </list>
/// </summary>
public static class NfoLocator
{
    public const string Extension = ".nfo";

    /// <param name="kind">Öğe türü.</param>
    /// <param name="fileRelativePath">Öğenin (dizi ve sezonda bir bölümünün) dosyası.</param>
    /// <returns>Öncelik sırasıyla aday yollar.</returns>
    public static IReadOnlyList<string> Candidates(MediaItemKind kind, string fileRelativePath)
    {
        var directory = Path.GetDirectoryName(fileRelativePath) ?? string.Empty;
        var segments = fileRelativePath.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        return kind switch
        {
            MediaItemKind.Movie => directory.Length > 0
                ? [Sibling(fileRelativePath), Path.Join(directory, "movie.nfo")]
                : [Sibling(fileRelativePath)],
            MediaItemKind.Episode or MediaItemKind.Video => [Sibling(fileRelativePath)],
            MediaItemKind.Series when segments.Length >= 2 => [Path.Join(segments[0], "tvshow.nfo")],
            MediaItemKind.Season when segments.Length >= 3 => [Path.Join(segments[0], segments[1], "season.nfo")],
            _ => [],
        };
    }

    private static string Sibling(string fileRelativePath) => Path.ChangeExtension(fileRelativePath, Extension);
}
