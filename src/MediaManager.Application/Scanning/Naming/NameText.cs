using System.Globalization;
using System.Text.RegularExpressions;

namespace MediaManager.Application.Scanning.Naming;

/// <summary>
/// Dosya ve klasör adlarından başlık çıkarmanın ortak kuralları (docs/Media-Naming.md): ayraçlar, sürüm etiketleri
/// (1080p, BluRay, x264 …) ve yıl. Bütün karşılaştırmalar kültürden bağımsızdır.
/// </summary>
internal static partial class NameText
{
    public const int MinimumYear = 1900;

    /// <summary>
    /// Ad boşluk içermiyorsa nokta ve alt çizgi ayraç sayılır (<c>The.Matrix.1999</c>). Baştaki yayın grubu etiketi
    /// (<c>[SubsPlease] One Piece</c>), fazla boşluk ve kenardaki ayraçlar silinir. Boşluklu adlarda sondaki nokta korunur
    /// (<c>G.O.R.A.</c>).
    /// </summary>
    public static string Clean(string value)
    {
        var withoutGroup = LeadingGroup().Replace(value, string.Empty);
        var spaced = withoutGroup.Contains(' ', StringComparison.Ordinal);
        var text = spaced ? withoutGroup : withoutGroup.Replace('.', ' ').Replace('_', ' ');
        var collapsed = string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return spaced ? collapsed.Trim(' ', '-', '(', '[', '_') : collapsed.Trim(' ', '-', '(', '[', '.', '_');
    }

    [GeneratedRegex(@"^\s*\[[^\]]*\]\s*", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingGroup();

    /// <summary>İlk sürüm etiketinden (çözünürlük, kaynak, codec …) itibaren her şeyi atar.</summary>
    public static string StripReleaseTags(string value)
    {
        var match = ReleaseTag().Match(value);
        return match.Success ? value[..match.Index] : value;
    }

    /// <summary>Temizlenmiş ve sürüm etiketlerinden arındırılmış başlık.</summary>
    public static string Title(string value) => Clean(StripReleaseTags(value));

    /// <summary>
    /// Addaki yıl: başlıkta da yıl benzeri sayı olabileceği için (<c>Blade Runner 2049 (2017)</c>, <c>1917.2019</c>) bütün
    /// adaylar toplanır, makul olmayanlar elenir, parantez veya köşeli parantez içindeki yıl tercih edilir, yoksa en sondaki
    /// makul yıl seçilir. Ad bir yılla başlayamaz (başlık boş kalırdı).
    /// </summary>
    /// <returns>Yıldan önceki başlık, yıl, yıldan sonraki metin ve yılın parantezli olup olmadığı; yıl yoksa <see langword="null"/>.</returns>
    public static YearSplit? SplitYear(string name)
    {
        var maximumYear = DateTime.UtcNow.Year + 1;
        var candidates = YearToken().Matches(name)
            .Select(match => new
            {
                Match = match,
                Year = int.Parse(match.Groups["year"].Value, CultureInfo.InvariantCulture),
                IsBracketed = match.Groups["open"].Success && match.Groups["close"].Success,
            })
            .Where(candidate => candidate.Year >= MinimumYear && candidate.Year <= maximumYear && candidate.Match.Index > 0)
            .ToList();
        if (candidates.Count == 0)
        {
            return null;
        }

        var chosen = candidates.LastOrDefault(candidate => candidate.IsBracketed) ?? candidates[^1];
        var title = Clean(name[..chosen.Match.Index]);
        return title.Length == 0
            ? null
            : new YearSplit(title, chosen.Year, name[(chosen.Match.Index + chosen.Match.Length)..], chosen.IsBracketed);
    }

    /// <summary>Başlık, yıl ve yıldan sonra kalan metin.</summary>
    internal sealed record YearSplit(string Title, int Year, string Rest, bool IsBracketed);

    // Bir ayraçtan sonra gelen, isteğe bağlı parantezli dört haneli yıl; yıldan sonra ad bitmeli veya ayraç gelmeli.
    [GeneratedRegex(@"(?<=[\s._\-\(\[])(?<open>[\(\[])?(?<year>(?:19|20)\d{2})(?<close>[\)\]])?(?=$|[\s._\-\(\[\)\]])", RegexOptions.CultureInvariant)]
    private static partial Regex YearToken();

    // Yaygın sürüm etiketleri; tek başına anlamlı sözcükler (web, dual, multi) kasıtlı olarak yok ("Charlotte's Web").
    [GeneratedRegex(
        @"(?<=^|[\s._\-\[\(])(?:480p|576p|720p|1080[pi]|2160p|4320p|4k|uhd|hdr10\+?|hdr|dolby[\s._-]?vision|blu-?ray|bdrip|brrip|bdremux|remux|web-?dl|webrip|hdtv|dvdrip|hdrip|x26[45]|h\.?26[45]|hevc|avc|xvid|divx|aac(?:2\.0)?|e?ac3|dts(?:-hd)?|truehd|atmos|flac|10bit|8bit|proper|repack|extended|unrated|imax|remastered)(?=$|[\s._\-\]\)])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReleaseTag();
}
