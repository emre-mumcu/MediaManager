using System.Collections.Frozen;
using System.Globalization;
using MediaManager.Domain.Common;

namespace MediaManager.Application.Metadata;

/// <summary>
/// Ülke adı → ISO 3166-1 alpha-2 kodu (ADR-0033). Tablo .NET'in yerleşik bölge verisinden (<see cref="RegionInfo"/>) çevrimdışı
/// kurulur: iki ve üç harfli kodlar, İngilizce ad ve bölgenin kendi dilindeki adı (<c>Türkiye</c>, <c>Deutschland</c>). Eşleştirme
/// <see cref="TextFolding"/> ile büyük/küçük harften ve aksanlardan bağımsızdır.
/// </summary>
public static class CountryCodes
{
    /// <summary>Yerleşik veride olmayan yaygın yazımlar.</summary>
    private static readonly (string Name, string Code)[] Aliases =
    [
        ("USA", "US"), ("United States of America", "US"), ("America", "US"), ("UK", "GB"), ("England", "GB"),
        ("Great Britain", "GB"), ("Turkey", "TR"), ("Türkiye", "TR"), ("Turkiye", "TR"), ("Russia", "RU"), ("South Korea", "KR"),
        ("Korea", "KR"), ("West Germany", "DE"), ("Soviet Union", "RU"), ("USSR", "RU"),
    ];

    private static readonly Lazy<FrozenDictionary<string, string>> Table = new(Build);

    /// <returns>Tanınmayan adlarda <see langword="null"/>.</returns>
    public static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : Table.Value.GetValueOrDefault(TextFolding.Fold(value.Trim()));

    private static FrozenDictionary<string, string> Build()
    {
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        void Add(string name, string code) => table.TryAdd(TextFolding.Fold(name), code);

        foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            RegionInfo region;
            try
            {
                region = new RegionInfo(culture.Name);
            }
            catch (ArgumentException)
            {
                continue;
            }

            var code = region.TwoLetterISORegionName;
            if (code.Length != 2 || !code.All(char.IsAsciiLetterUpper))
            {
                continue;
            }

            Add(code, code);
            Add(region.ThreeLetterISORegionName, code);
            Add(region.EnglishName, code);
            Add(region.NativeName, code);
        }

        foreach (var (name, code) in Aliases)
        {
            table[TextFolding.Fold(name)] = code;
        }

        return table.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
