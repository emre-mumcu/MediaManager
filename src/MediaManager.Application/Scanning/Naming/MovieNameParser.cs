using System.Globalization;
using System.Text.RegularExpressions;

namespace MediaManager.Application.Scanning.Naming;

/// <summary>Dosya adından çıkarılan film bilgisi.</summary>
/// <param name="Title">Temizlenmiş başlık.</param>
/// <param name="Year">Bulunan yıl; yoksa <c>null</c> (dosya film olarak tanınmaz).</param>
public sealed record ParsedName(string Title, int? Year)
{
    /// <summary>Aynı filmin sürümü: <c>Film (2010) - 4K.mkv</c> → <c>4K</c>.</summary>
    public string? VersionLabel { get; init; }

    /// <summary>Çok parçalı dosyanın parça numarası: <c>cd1</c>, <c>part2</c>, <c>disc1</c>.</summary>
    public int? PartNumber { get; init; }
}

/// <summary>
/// Film adı ayrıştırıcısı (P0 §6, docs/Media-Naming.md).
/// <list type="bullet">
/// <item>Biçimler: <c>Film Adı (2010).mkv</c>, <c>Film Adı [2010].mkv</c>, <c>Film.Adı.2010.1080p.BluRay.mkv</c>. Yıl dosya adında
/// yoksa üst klasöre bakılır (<c>Film Adı (2010)\film.mkv</c>).</item>
/// <item>Sürüm: parantezli yıldan sonra <c> - Etiket</c> veya <c>[Etiket]</c> (<c>Film (2010) - Director's Cut.mkv</c>). Noktalı
/// sürüm etiketleri (<c>.1080p.BluRay</c>) sürüm sayılmaz.</item>
/// <item>Parça: <c>cd1</c>, <c>dvd1</c>, <c>part1</c>, <c>pt1</c>, <c>disc1</c>, <c>disk1</c>. Yalnızca yıldan sonra veya (yıl yoksa)
/// adın sonunda; böylece <c>… Deathly Hallows Part 1 (2010)</c> başlığın parçası kalır.</item>
/// </list>
/// </summary>
public static partial class MovieNameParser
{
    private const int MaxVersionLabelLength = 50;

    public static ParsedName Parse(string relativePath)
    {
        var fileName = Path.GetFileNameWithoutExtension(relativePath);
        if (NameText.SplitYear(fileName) is { } split)
        {
            var (rest, part) = RemovePart(split.Rest, anywhere: true);
            return new ParsedName(split.Title, split.Year)
            {
                VersionLabel = split.IsBracketed ? VersionLabel(rest) : null,
                PartNumber = part,
            };
        }

        var (name, trailingPart) = RemovePart(fileName, anywhere: false);
        var parentFolder = Path.GetFileName(Path.GetDirectoryName(relativePath));
        if (!string.IsNullOrEmpty(parentFolder) && NameText.SplitYear(parentFolder) is { } folder)
        {
            return new ParsedName(folder.Title, folder.Year) { PartNumber = trailingPart };
        }

        var title = NameText.Title(name);
        return new ParsedName(title.Length > 0 ? title : NameText.Clean(fileName), Year: null) { PartNumber = trailingPart };
    }

    /// <summary><c> - 4K</c> veya <c> [Director's Cut]</c>; başka biçimde kalan metin sürüm değildir.</summary>
    private static string? VersionLabel(string rest)
    {
        var match = VersionPattern().Match(rest);
        if (!match.Success)
        {
            return null;
        }

        var label = match.Groups["label"].Value.Trim();
        return label.Length is > 0 and <= MaxVersionLabelLength ? label : null;
    }

    /// <param name="text">Parçanın aranacağı metin.</param>
    /// <param name="anywhere">Yıldan sonraki metinde her yerde; aksi halde yalnızca adın sonunda.</param>
    private static (string Text, int? Part) RemovePart(string text, bool anywhere)
    {
        var match = PartPattern().Match(text);
        if (!match.Success || (!anywhere && match.Index + match.Length != text.Length))
        {
            return (text, null);
        }

        return (text.Remove(match.Index, match.Length), int.Parse(match.Groups["part"].Value, CultureInfo.InvariantCulture));
    }

    [GeneratedRegex(@"^\s*(?:-\s+(?<label>.+)|\[(?<label>[^\]]+)\])\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();

    [GeneratedRegex(@"[\s._\-]*[\[\(]?(?<![a-z])(?:cd|dvd|part|pt|disc|disk)[\s._\-]?(?<part>\d{1,2})[\]\)]?(?=$|[\s._\-\[\(])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PartPattern();
}
