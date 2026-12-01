using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using MediaManager.Domain.Metadata;

namespace MediaManager.Application.Metadata;

/// <summary>NFO'dan okunan kişi.</summary>
public sealed record NfoPerson(string Name, PersonRole Role, string? Character);

/// <summary>
/// Yerel NFO dosyasının içeriği (Kodi/Jellyfin biçimi: <c>movie</c>, <c>tvshow</c>, <c>season</c>, <c>episodedetails</c>). Alanların
/// hepsi isteğe bağlıdır; boş liste "NFO bu alanı vermiyor" demektir.
/// </summary>
public sealed record NfoMetadata(
    string? Title,
    string? OriginalTitle,
    string? SortTitle,
    int? Year,
    DateOnly? Premiered,
    string? Plot,
    int? UserRating,
    string? Collection,
    IReadOnlyList<string> Genres,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Countries,
    IReadOnlyList<NfoPerson> People);

/// <summary>
/// NFO ayrıştırıcısı (P0 §6 kaynak 2, ADR-0033). Saf koddur; dosyayı çağıran okur. Güvenlik: DTD işleme kapalı, dış kaynak çözücü
/// yok (XXE yok), belge en fazla <see cref="MaxCharacters"/> karakter. Bazı NFO'lar yalnızca bir adres içerir veya XML'den önce
/// metin barındırır; XML bölümü yoksa veya bozuksa <see langword="null"/> döner.
/// </summary>
public static class NfoParser
{
    public const int MaxCharacters = 1_000_000;

    private static readonly XmlReaderSettings Settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersInDocument = MaxCharacters,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };

    private static readonly string[] GenreSeparators = [" / ", "/", "|", ";"];

    public static NfoMetadata? Parse(string text)
    {
        var start = text.IndexOf('<', StringComparison.Ordinal);
        if (start < 0 || text.Length > MaxCharacters)
        {
            return null;
        }

        XElement root;
        try
        {
            using var reader = XmlReader.Create(new StringReader(text[start..]), Settings);
            root = XElement.Load(reader);
        }
        catch (XmlException)
        {
            return null;
        }

        string? Value(string name) => root.Elements(name).Select(e => e.Value.Trim()).FirstOrDefault(v => v.Length > 0);
        IReadOnlyList<string> Values(string name) =>
            root.Elements(name).Select(e => e.Value.Trim()).Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var premiered = Date(Value("premiered")) ?? Date(Value("aired"));
        var year = Int(Value("year")) is { } y and >= 1880 and <= 2200 ? y : premiered?.Year;
        var set = root.Element("set") is { } setElement
            ? (setElement.Element("name")?.Value ?? (setElement.HasElements ? null : setElement.Value))?.Trim()
            : null;

        return new NfoMetadata(
            Value("title"),
            Value("originaltitle"),
            Value("sorttitle"),
            year,
            premiered,
            Value("plot") ?? Value("outline"),
            Int(Value("userrating")) is { } rating and >= 1 and <= 10 ? rating : null,
            string.IsNullOrWhiteSpace(set) ? null : set,
            Values("genre").SelectMany(SplitGenres).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Values("tag"),
            Values("country"),
            People(root));
    }

    /// <summary>Tür metnini parçalar: <c>Dram / Komedi</c>, <c>Dram|Komedi</c>, <c>Dram;Komedi</c>.</summary>
    public static IEnumerable<string> SplitGenres(string value) =>
        value.Split(GenreSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static List<NfoPerson> People(XElement root)
    {
        var people = root.Elements("actor")
            .Select(actor => (Name: actor.Element("name")?.Value.Trim(), Character: actor.Element("role")?.Value.Trim(), Order: Int(actor.Element("order")?.Value)))
            .Where(actor => !string.IsNullOrEmpty(actor.Name))
            .Select((actor, index) => (actor.Name, actor.Character, Order: actor.Order ?? int.MaxValue, Index: index))
            .OrderBy(actor => actor.Order).ThenBy(actor => actor.Index)
            .Select(actor => new NfoPerson(actor.Name!, PersonRole.Actor, string.IsNullOrEmpty(actor.Character) ? null : actor.Character))
            .ToList();
        people.AddRange(Names(root, "director").Select(name => new NfoPerson(name, PersonRole.Director, null)));
        people.AddRange(Names(root, "credits").Concat(Names(root, "writer")).Select(name => new NfoPerson(name, PersonRole.Writer, null)));
        people.AddRange(Names(root, "producer").Select(name => new NfoPerson(name, PersonRole.Producer, null)));
        return people;
    }

    private static IEnumerable<string> Names(XElement root, string element) =>
        root.Elements(element).Select(e => (e.Element("name")?.Value ?? e.Value).Trim()).Where(name => name.Length > 0);

    private static int? Int(string? value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;

    private static DateOnly? Date(string? value) =>
        value is { Length: >= 10 } && DateOnly.TryParseExact(value[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;
}
