using System.Text.RegularExpressions;

namespace MediaManager.Application.Metadata;

/// <summary>
/// Gömülü başlığın kullanılabilir olup olmadığı (ADR-0033, P0 §6 onaylı istisna). Gömülü başlık sık sık sürüm adı
/// (<c>Film.2010.1080p.x264-GRP</c>) veya web adresidir; böyle başlıklar dosya adından ayrıştırılan başlığı ezmez.
/// </summary>
public static partial class EmbeddedTitles
{
    /// <summary>Başlık "temiz" mi: adres, dosya uzantısı, sürüm/çözünürlük/codec belirteci veya nokta/alt çizgi ayracı içermiyor.</summary>
    public static bool IsClean(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return false;
        }

        var value = title.Trim();
        return !value.Contains("://", StringComparison.Ordinal)
            && !value.Contains("www.", StringComparison.OrdinalIgnoreCase)
            && !Extension().IsMatch(value)
            && !ReleaseToken().IsMatch(value)
            && !DottedName().IsMatch(value);
    }

    [GeneratedRegex(@"\.(mkv|mp4|m4v|avi|mov|wmv|ts|m2ts|webm|mpg|mpeg|flv)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Extension();

    [GeneratedRegex(
        @"(?<![a-z0-9])(480p|576p|720p|1080[pi]|2160p|x26[45]|h\.?26[45]|hevc|xvid|divx|blu-?ray|brrip|bdrip|webrip|web-?dl|hdtv|dvdrip|hdrip|remux|10bit|aac|ac3|dts|yify|rarbg)(?![a-z0-9])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReleaseToken();

    /// <summary>Boşluk yok, en az üç parça nokta veya alt çizgiyle ayrılmış: <c>The.Matrix.1999</c>, <c>bir_film_adi</c>.</summary>
    [GeneratedRegex(@"^[^\s._]+([._][^\s._]+){2,}$", RegexOptions.CultureInvariant)]
    private static partial Regex DottedName();
}
