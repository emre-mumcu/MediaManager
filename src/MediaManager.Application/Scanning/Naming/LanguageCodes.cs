using System.Collections.Frozen;
using System.Globalization;

namespace MediaManager.Application.Scanning.Naming;

/// <summary>
/// Dil adı veya kodunu ISO 639-2/B koduna çevirir (<c>tr</c>, <c>tur</c>, <c>Turkish</c>, <c>Türkçe</c> → <c>tur</c>;
/// <c>de</c>, <c>deu</c>, <c>German</c>, <c>Deutsch</c> → <c>ger</c>). 639-2/B seçildi, çünkü FFmpeg ve Matroska gömülü
/// akışlarda bu biçimi bildirir; harici ve gömülü altyazıların dili böylece aynı biçimdedir (docs/Media-Naming.md).
/// Veri .NET'in çevrimdışı kültür bilgisinden üretilir; ağ erişimi yoktur.
/// </summary>
public static class LanguageCodes
{
    /// <summary>639-2/T ile 639-2/B'nin farklı olduğu diller.</summary>
    private static readonly FrozenDictionary<string, string> TerminologyToBibliographic = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["deu"] = "ger", ["fra"] = "fre", ["zho"] = "chi", ["ces"] = "cze", ["nld"] = "dut", ["ell"] = "gre", ["fas"] = "per",
        ["ron"] = "rum", ["slk"] = "slo", ["sqi"] = "alb", ["hye"] = "arm", ["eus"] = "baq", ["mya"] = "bur", ["kat"] = "geo",
        ["isl"] = "ice", ["mkd"] = "mac", ["mri"] = "mao", ["msa"] = "may", ["bod"] = "tib", ["cym"] = "wel",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, string> Lookup = Build();

    /// <summary>Tanınan dil için 639-2/B kodu; tanınmıyorsa <see langword="null"/>. Bölge eki (<c>pt-BR</c>) yok sayılır.</summary>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (Lookup.TryGetValue(trimmed, out var code))
        {
            return code;
        }

        var separator = trimmed.IndexOfAny(['-', '_']);
        return separator > 0 && Lookup.TryGetValue(trimmed[..separator], out code) ? code : null;
    }

    private static FrozenDictionary<string, string> Build()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var culture in CultureInfo.GetCultures(CultureTypes.NeutralCultures))
        {
            var terminology = culture.ThreeLetterISOLanguageName;
            if (culture.TwoLetterISOLanguageName.Length != 2 || terminology.Length != 3)
            {
                continue;
            }

            var bibliographic = TerminologyToBibliographic.GetValueOrDefault(terminology, terminology);
            foreach (var key in new[] { culture.TwoLetterISOLanguageName, terminology, bibliographic, culture.EnglishName, culture.NativeName })
            {
                // İlk gelen kazanır: "zh" gibi birden fazla nötr kültürde (Hans/Hant) aynı kod kalır.
                map.TryAdd(key, bibliographic);
            }
        }

        return map.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}
