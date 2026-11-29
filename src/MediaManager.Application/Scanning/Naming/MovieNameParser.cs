using System.Globalization;
using System.Text.RegularExpressions;

namespace MediaManager.Application.Scanning.Naming;

/// <summary>Dosya adından çıkarılan başlık ve yıl.</summary>
/// <param name="Title">Temizlenmiş başlık.</param>
/// <param name="Year">Bulunan yıl; yoksa <c>null</c> (dosya film olarak tanınmaz).</param>
public sealed record ParsedName(string Title, int? Year);

/// <summary>
/// Phase 3'ün basit film adı ayrıştırıcısı (P0 §6). Desteklenen biçimler:
/// <c>Film Adı (2010).mkv</c>, <c>Film Adı [2010].mkv</c>, <c>Film.Adı.2010.1080p.BluRay.mkv</c>.
/// Yıl dosya adında yoksa üst klasör adına bakılır (<c>Film Adı (2010)\film.mkv</c>).
/// Dizi, sürüm, parça ve ekstra kalıpları Phase 6'da (İB 6.2) eklenir.
/// </summary>
/// <remarks>
/// Başlıkta da yıl benzeri sayı olabileceği için (<c>Blade Runner 2049 (2017)</c>, <c>1917.2019.1080p</c>)
/// bütün yıl adayları toplanır: makul olmayanlar elenir, parantez/köşeli parantez içindeki yıl tercih edilir,
/// yoksa en sondaki makul yıl seçilir. Ad bir yılla başlayamaz (başlık boş kalırdı).
/// </remarks>
public static partial class MovieNameParser
{
    private const int MinimumYear = 1900;

    public static ParsedName Parse(string relativePath)
    {
        var fileName = Path.GetFileNameWithoutExtension(relativePath);
        if (TryParseWithYear(fileName) is { } fromFile)
        {
            return fromFile;
        }

        var parentFolder = Path.GetFileName(Path.GetDirectoryName(relativePath));
        if (!string.IsNullOrEmpty(parentFolder) && TryParseWithYear(parentFolder) is { } fromFolder)
        {
            return fromFolder;
        }

        return new ParsedName(Clean(fileName), Year: null);
    }

    private static ParsedName? TryParseWithYear(string name)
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
        return title.Length > 0 ? new ParsedName(title, chosen.Year) : null;
    }

    /// <summary>Ayraç olarak kullanılan nokta ve alt çizgileri boşluğa çevirir, fazla boşluk ve ayraçları siler.</summary>
    private static string Clean(string value)
    {
        var text = value.Contains(' ', StringComparison.Ordinal) ? value : value.Replace('.', ' ').Replace('_', ' ');
        return string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim(' ', '-', '(', '[', '.', '_');
    }

    // Bir ayraçtan sonra gelen, isteğe bağlı parantezli dört haneli yıl; yıldan sonra ad bitmeli veya ayraç gelmeli.
    [GeneratedRegex(@"(?<=[\s._\-\(\[])(?<open>[\(\[])?(?<year>(?:19|20)\d{2})(?<close>[\)\]])?(?=$|[\s._\-\(\[\)\]])", RegexOptions.CultureInvariant)]
    private static partial Regex YearToken();
}
