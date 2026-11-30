using System.Globalization;
using System.Text.RegularExpressions;

namespace MediaManager.Application.Scanning.Naming;

/// <summary>Dizi bölümü bilgisi.</summary>
/// <param name="SeriesTitle">Dizi adı (dizi klasöründen, yoksa dosya adından).</param>
/// <param name="SeriesYear">Dizinin yılı (ör. <c>Dizi Adı (2015)</c>).</param>
/// <param name="Season">Sezon; 0 özel bölümler. Yayın tarihli bölümlerde <see langword="null"/>.</param>
/// <param name="Episode">Bölüm numarası; yayın tarihli bölümlerde <see langword="null"/>.</param>
/// <param name="EpisodeEnd">Çok bölümlü dosyada son bölüm (<c>S01E01-E03</c> → 3).</param>
/// <param name="AirDate">Yayın tarihli bölüm (<c>Dizi 2024-01-15</c>).</param>
/// <param name="EpisodeTitle">Bölüm adı (<c>… S01E02 - Bölüm Adı</c>).</param>
public sealed record ParsedEpisode(
    string SeriesTitle,
    int? SeriesYear,
    int? Season,
    int? Episode,
    int? EpisodeEnd,
    DateOnly? AirDate,
    string? EpisodeTitle);

/// <summary>
/// Dizi bölümü ayrıştırıcısı (P0 §6, docs/Media-Naming.md). Sırasıyla denenen kalıplar:
/// <list type="number">
/// <item><c>S01E02</c>, <c>s1e2</c>, çok bölümlü <c>S01E01-E02</c>, <c>S01E01E02</c>, <c>S01E01-02</c>, <c>S01E01-S01E02</c>.</item>
/// <item><c>1x02</c>, <c>1x02-03</c>, <c>1x02-1x03</c>.</item>
/// <item>Sözcüklerle: <c>Season 1 Episode 2</c>, <c>Sezon 1 Bölüm 2</c>, <c>Staffel 1 Folge 2</c>, <c>1. Sezon 2. Bölüm</c>.</item>
/// <item>Sezon klasöründe <c>E02</c>, <c>Ep 2</c>, <c>Episode 2</c>, <c>Bölüm 2</c>, <c>2. Bölüm</c>, <c>Folge 2</c>.</item>
/// <item>Yayın tarihi: <c>2024-01-15</c>, <c>2024.01.15</c>.</item>
/// <item>Mutlak numara (anime): <c>Dizi - 012</c>; sezon klasöründen, yoksa 1.</item>
/// </list>
/// Dizi adı kütüphane köküne göre ilk klasörden alınır (<c>Dizi Adı (2015)\Season 01\…</c>); dosya kütüphane kökündeyse dosya
/// adındaki kalıptan önceki metin kullanılır.
/// </summary>
public static partial class EpisodeNameParser
{
    private const int SpecialsSeason = 0;

    /// <param name="relativePath">Kütüphane klasörüne göreli yol.</param>
    /// <returns>Bölüm tanınamazsa <see langword="null"/>.</returns>
    public static ParsedEpisode? Parse(string relativePath)
    {
        var segments = relativePath.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        var fileName = Path.GetFileNameWithoutExtension(segments[^1]);
        var folders = segments[..^1];
        var folderSeason = folders.Length > 0 ? SeasonFromFolder(folders[^1]) : null;
        var seriesFolder = folders.Length > 0 && SeasonFromFolder(folders[0]) is null ? folders[0] : null;

        return FromSeasonEpisode(fileName, seriesFolder)
            ?? FromCrossFormat(fileName, seriesFolder)
            ?? FromSeasonAndEpisodeWords(fileName, seriesFolder)
            ?? (folderSeason is { } season ? FromEpisodeWord(fileName, seriesFolder, season) : null)
            ?? FromAirDate(fileName, seriesFolder)
            ?? FromAbsoluteNumber(fileName, seriesFolder, folderSeason);
    }

    /// <summary>Sezon klasörü numarası: <c>Season 01</c>, <c>Sezon 1</c>, <c>1. Sezon</c>, <c>S01</c>, <c>Staffel 1</c>, <c>Specials</c> → 0.</summary>
    public static int? SeasonFromFolder(string folderName)
    {
        if (SpecialsFolder().IsMatch(folderName))
        {
            return SpecialsSeason;
        }

        var match = SeasonFolder().Match(folderName);
        return match.Success ? int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture) : null;
    }

    private static ParsedEpisode? FromSeasonEpisode(string fileName, string? seriesFolder)
    {
        var match = SeasonEpisode().Match(fileName);
        if (!match.Success)
        {
            return null;
        }

        var episode = Number(match.Groups["episode"]);
        var end = match.Groups["end"].Captures.Count > 0 ? int.Parse(match.Groups["end"].Captures[^1].Value, CultureInfo.InvariantCulture) : (int?)null;
        return Build(fileName, match, seriesFolder, Number(match.Groups["season"]), episode, end > episode ? end : null, null);
    }

    private static ParsedEpisode? FromCrossFormat(string fileName, string? seriesFolder)
    {
        var match = CrossFormat().Match(fileName);
        if (!match.Success)
        {
            return null;
        }

        var episode = Number(match.Groups["episode"]);
        var end = match.Groups["end"].Success ? Number(match.Groups["end"]) : (int?)null;
        return Build(fileName, match, seriesFolder, Number(match.Groups["season"]), episode, end > episode ? end : null, null);
    }

    private static ParsedEpisode? FromSeasonAndEpisodeWords(string fileName, string? seriesFolder)
    {
        var match = SeasonAndEpisodeWords().Match(fileName);
        return match.Success ? Build(fileName, match, seriesFolder, Number(match.Groups["season"]), Number(match.Groups["episode"]), null, null) : null;
    }

    private static ParsedEpisode? FromEpisodeWord(string fileName, string? seriesFolder, int season)
    {
        var match = EpisodeWord().Match(fileName);
        return match.Success ? Build(fileName, match, seriesFolder, season, Number(match.Groups["episode"]), null, null) : null;
    }

    private static ParsedEpisode? FromAirDate(string fileName, string? seriesFolder)
    {
        var match = AirDate().Match(fileName);
        if (!match.Success
            || !DateOnly.TryParseExact(
                $"{match.Groups["y"].Value}-{match.Groups["m"].Value}-{match.Groups["d"].Value}", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return null;
        }

        return Build(fileName, match, seriesFolder, null, null, null, date);
    }

    private static ParsedEpisode? FromAbsoluteNumber(string fileName, string? seriesFolder, int? folderSeason)
    {
        var match = AbsoluteNumber().Match(fileName);
        return match.Success
            ? Build(fileName, match, seriesFolder, folderSeason ?? 1, Number(match.Groups["episode"]), null, null)
            : null;
    }

    private static ParsedEpisode? Build(string fileName, Match match, string? seriesFolder, int? season, int? episode, int? end, DateOnly? airDate)
    {
        var source = seriesFolder ?? fileName[..match.Index];
        string title;
        int? year;
        if (NameText.SplitYear(source) is { } split && (seriesFolder is not null || string.IsNullOrWhiteSpace(NameText.Clean(split.Rest))))
        {
            (title, year) = (split.Title, split.Year);
        }
        else
        {
            (title, year) = (NameText.Title(source), null);
        }

        if (title.Length == 0)
        {
            return null;
        }

        var episodeTitle = NameText.Title(fileName[(match.Index + match.Length)..]);
        return new ParsedEpisode(title, year, season, episode, end, airDate, episodeTitle.Length > 0 ? episodeTitle : null);
    }

    private static int Number(Group group) => int.Parse(group.Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(
        @"(?<![a-z0-9])s(?<season>\d{1,4})[\s._-]?e(?<episode>\d{1,4})(?:(?:-(?:s\d{1,4})?e?|[\s._]?e)(?<end>\d{1,4})(?![\dpi]))*(?![a-z0-9])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeasonEpisode();

    [GeneratedRegex(@"(?<![\da-z])(?<season>\d{1,2})x(?<episode>\d{2,3})(?:-(?:\d{1,2}x)?(?<end>\d{2,3}))?(?![\dp])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CrossFormat();

    [GeneratedRegex(
        @"(?:^|[\s._-])(?:(?:season|sezon|staffel|saison)[\s._-]*(?<season>\d{1,4})[\s._-]*(?:episode|bölüm|bolum|folge|épisode)[\s._-]*(?<episode>\d{1,4})|(?<season>\d{1,2})\.?\s*sezon[\s._-]*(?<episode>\d{1,4})\.?\s*(?:bölüm|bolum))(?![\dpi])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeasonAndEpisodeWords();

    [GeneratedRegex(
        @"(?:^|[\s._-])(?:(?:e|ep|episode|bölüm|bolum|folge|épisode)[\s._-]?(?<episode>\d{1,4})(?![\dpi])|(?<episode>\d{1,4})\.?\s*(?:bölüm|bolum)(?![a-zçğıöşü]))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EpisodeWord();

    [GeneratedRegex(@"(?<![\d])(?<y>(?:19|20)\d{2})[.\-_ ](?<m>\d{2})[.\-_ ](?<d>\d{2})(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex AirDate();

    [GeneratedRegex(@"\s-\s(?<episode>\d{1,4})(?=$|[\s._\[\(-])", RegexOptions.CultureInvariant)]
    private static partial Regex AbsoluteNumber();

    [GeneratedRegex(@"^(?:(?:season|sezon|staffel|saison|temporada)[\s._-]*(?<n>\d{1,4})|s(?<n>\d{1,4})|(?<n>\d{1,2})\.?\s*sezon)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeasonFolder();

    [GeneratedRegex(@"^(?:specials?|özel bölümler|ozel bolumler|özel)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SpecialsFolder();
}
