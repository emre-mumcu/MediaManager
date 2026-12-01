using System.Collections.Frozen;
using System.Globalization;

namespace MediaManager.Web.Localization;

/// <summary>
/// Ülke ve dil kodlarının kullanıcının dilindeki adları (ADR-0033). Ülke ISO 3166-1 alpha-2 (<see cref="RegionInfo"/>), dil ISO
/// 639-2/B koddur; .NET kültürleri 639-2/T kullandığı için farklı olan kodlar çevrilir (<c>ger</c> → <c>deu</c>). Tanınmayan kod
/// olduğu gibi gösterilir.
/// </summary>
internal static class RegionNames
{
    private static readonly FrozenDictionary<string, string> BibliographicToTerminology = new Dictionary<string, string>
    {
        ["alb"] = "sqi", ["arm"] = "hye", ["baq"] = "eus", ["bur"] = "mya", ["chi"] = "zho", ["cze"] = "ces", ["dut"] = "nld",
        ["fre"] = "fra", ["geo"] = "kat", ["ger"] = "deu", ["gre"] = "ell", ["ice"] = "isl", ["mac"] = "mkd", ["mao"] = "mri",
        ["may"] = "msa", ["per"] = "fas", ["rum"] = "ron", ["slo"] = "slk", ["tib"] = "bod", ["wel"] = "cym",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly Lazy<FrozenDictionary<string, CultureInfo>> Languages = new(() =>
        CultureInfo.GetCultures(CultureTypes.NeutralCultures)
            .Where(culture => culture.ThreeLetterISOLanguageName.Length == 3)
            .GroupBy(culture => culture.ThreeLetterISOLanguageName, StringComparer.Ordinal)
            .ToFrozenDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal));

    public static string Country(string code)
    {
        try
        {
            return new RegionInfo(code).DisplayName;
        }
        catch (ArgumentException)
        {
            return code;
        }
    }

    public static string Language(string code)
    {
        var terminology = BibliographicToTerminology.GetValueOrDefault(code, code);
        return Languages.Value.TryGetValue(terminology, out var culture) ? culture.DisplayName : code;
    }
}
