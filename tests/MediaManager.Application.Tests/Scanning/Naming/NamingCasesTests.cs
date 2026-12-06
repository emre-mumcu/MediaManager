using System.Globalization;
using System.Text.RegularExpressions;
using MediaManager.Application.Scanning.Naming;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;

namespace MediaManager.Application.Tests.Scanning.Naming;

/// <summary>
/// Dosya adı ayrıştırıcı test seti (İB 6.2; Phase 6 kabul kriteri 2: en az 200 örnek, %100 geçer). Olgular
/// <c>naming-cases.txt</c> dosyasındadır; her satır ayrı bir test olarak çalışır. Belirtilmeyen alanların boş olması beklenir.
/// </summary>
public sealed partial class NamingCasesTests
{
    public const int MinimumCaseCount = 200;

    public static TheoryData<string> Cases()
    {
        var data = new TheoryData<string>();
        foreach (var line in ReadLines())
        {
            data.Add(line);
        }

        return data;
    }

    [Fact]
    public void Test_set_has_at_least_two_hundred_cases() =>
        Assert.True(ReadLines().Count >= MinimumCaseCount, $"Test setinde {ReadLines().Count} olgu var.");

    [Theory]
    [MemberData(nameof(Cases))]
    public void Case_is_parsed_as_expected(string line)
    {
        var parts = line.Split(" | ");
        Assert.Equal(3, parts.Length);
        var (library, path, expected) = (parts[0].Trim(), parts[1].Trim(), parts[2].Trim());
        var kind = expected.Split(' ')[0];
        var values = Values(expected);

        if (library == "sub")
        {
            AssertSubtitle(path, kind, values);
            return;
        }

        var parsed = MediaPathParser.Parse(path, library switch
        {
            "movies" => LibraryKind.Movies,
            "tv" => LibraryKind.TvShows,
            "videos" => LibraryKind.Videos,
            "photos" => LibraryKind.Photos,
            _ => throw new InvalidOperationException($"Bilinmeyen kütüphane: {library}"),
        });

        switch (kind)
        {
            case "ignored":
                Assert.Equal(MediaPathKind.Ignored, parsed.Kind);
                break;
            case "photo":
                Assert.Equal(MediaPathKind.Photo, parsed.Kind);
                Assert.Equal(values["title"], parsed.Title);
                break;
            case "video":
            case "unmatched":
                Assert.Equal(kind == "video" ? MediaPathKind.Video : MediaPathKind.Unmatched, parsed.Kind);
                Assert.Equal(values["title"], parsed.Title);
                break;
            case "movie":
                Assert.Equal(MediaPathKind.Movie, parsed.Kind);
                Assert.Equal(values["title"], parsed.Title);
                Assert.Equal(Int(values, "year"), parsed.Year);
                Assert.Equal(values.GetValueOrDefault("version"), parsed.Movie!.VersionLabel);
                Assert.Equal(Int(values, "part"), parsed.Movie.PartNumber);
                break;
            case "episode":
                Assert.Equal(MediaPathKind.Episode, parsed.Kind);
                var episode = parsed.Episode!;
                Assert.Equal(values["series"], episode.SeriesTitle);
                Assert.Equal(Int(values, "year"), episode.SeriesYear);
                Assert.Equal(Int(values, "season"), episode.Season);
                Assert.Equal(Int(values, "episode"), episode.Episode);
                Assert.Equal(Int(values, "end"), episode.EpisodeEnd);
                Assert.Equal(values.TryGetValue("date", out var date) ? DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null, episode.AirDate);
                Assert.Equal(values.GetValueOrDefault("eptitle"), episode.EpisodeTitle);
                break;
            case "extra":
                Assert.Equal(MediaPathKind.Extra, parsed.Kind);
                Assert.Equal(Enum.Parse<ExtraType>(values["type"]), parsed.Extra!.Type);
                Assert.Equal(values["owner"].Replace('\\', Path.DirectorySeparatorChar), parsed.Extra.OwnerFolder);
                Assert.Equal(values["title"], parsed.Extra.Title);
                break;
            default:
                throw new InvalidOperationException($"Bilinmeyen beklenti: {kind}");
        }
    }

    private static void AssertSubtitle(string path, string kind, Dictionary<string, string> values)
    {
        var parsed = SubtitleNameParser.Parse(path);
        if (kind == "notsubtitle")
        {
            Assert.Null(parsed);
            return;
        }

        Assert.NotNull(parsed);
        Assert.Equal(values["base"], parsed.VideoBaseName);
        Assert.Equal(values["format"], parsed.Format);
        Assert.Equal(values.GetValueOrDefault("lang"), parsed.Language);
        Assert.Equal(values.ContainsKey("forced"), parsed.IsForced);
        Assert.Equal(values.ContainsKey("default"), parsed.IsDefault);
        Assert.Equal(values.ContainsKey("hi"), parsed.IsHearingImpaired);
    }

    private static int? Int(Dictionary<string, string> values, string key) =>
        values.TryGetValue(key, out var value) ? int.Parse(value, CultureInfo.InvariantCulture) : null;

    /// <summary><c>anahtar="değer"</c>, <c>anahtar=değer</c> ve tek başına bayraklar (<c>forced</c>).</summary>
    private static Dictionary<string, string> Values(string expected)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in Token().Matches(expected).Skip(1))
        {
            values[match.Groups["key"].Value] = match.Groups["quoted"].Success ? match.Groups["quoted"].Value
                : match.Groups["plain"].Success ? match.Groups["plain"].Value
                : string.Empty;
        }

        return values;
    }

    private static List<string> ReadLines()
    {
        using var stream = typeof(NamingCasesTests).Assembly.GetManifestResourceStream("naming-cases.txt")
            ?? throw new InvalidOperationException("naming-cases.txt gömülü kaynağı bulunamadı.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd()
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.Length > 0 && !line.StartsWith('#', StringComparison.Ordinal))
            .ToList();
    }

    [GeneratedRegex("(?<key>[a-z]+)(?:=(?:\"(?<quoted>[^\"]*)\"|(?<plain>\\S+)))?")]
    private static partial Regex Token();
}
