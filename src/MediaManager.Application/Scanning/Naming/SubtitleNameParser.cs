using System.Collections.Frozen;

namespace MediaManager.Application.Scanning.Naming;

/// <summary>Harici altyazı dosyası.</summary>
/// <param name="VideoBaseName">Ait olduğu videonun uzantısız adı (aynı klasörde veya <c>Subs</c> alt klasöründe aranır).</param>
/// <param name="Format">Uzantı, küçük harf (<c>srt</c>, <c>ass</c> …).</param>
/// <param name="Language">ISO 639-2/B kodu; belirtilmemişse <see langword="null"/>.</param>
/// <param name="IsForced">Yalnızca yabancı dil konuşmalarını çeviren altyazı.</param>
/// <param name="IsDefault">Varsayılan olarak açılacak altyazı.</param>
/// <param name="IsHearingImpaired">İşitme engelliler için (SDH, CC).</param>
public sealed record ParsedSubtitle(string VideoBaseName, string Format, string? Language, bool IsForced, bool IsDefault, bool IsHearingImpaired);

/// <summary>
/// Harici altyazı adları (P0 §6, docs/Media-Naming.md): <c>Film.srt</c>, <c>Film.tr.srt</c>, <c>Film.en.forced.srt</c>,
/// <c>Film.eng.sdh.srt</c>, <c>Film.Türkçe.default.srt</c>. Ad sondan başa okunur: bayraklar (<c>forced</c>, <c>default</c>,
/// <c>sdh</c>, <c>cc</c>, <c>hi</c>) ve en fazla bir dil; kalan kısım videonun adıdır.
/// </summary>
public static class SubtitleNameParser
{
    private static readonly FrozenSet<string> Extensions =
        new[] { ".srt", ".ass", ".ssa", ".vtt", ".sub", ".smi" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public static bool IsSubtitle(string path) => Extensions.Contains(Path.GetExtension(path));

    /// <returns>Altyazı uzantısı değilse <see langword="null"/>.</returns>
    public static ParsedSubtitle? Parse(string relativePath)
    {
        if (!IsSubtitle(relativePath))
        {
            return null;
        }

        var format = Path.GetExtension(relativePath)[1..].ToLowerInvariant();
        var tokens = Path.GetFileNameWithoutExtension(relativePath).Split('.').ToList();
        string? language = null;
        bool forced = false, isDefault = false, hearingImpaired = false;

        // İlk parça her zaman video adına aittir; bayrak ve dil yalnızca sonraki parçalardan okunur.
        while (tokens.Count > 1)
        {
            var token = tokens[^1];
            if (token.Equals("forced", StringComparison.OrdinalIgnoreCase) || token.Equals("foreign", StringComparison.OrdinalIgnoreCase))
            {
                forced = true;
            }
            else if (token.Equals("default", StringComparison.OrdinalIgnoreCase))
            {
                isDefault = true;
            }
            else if (token.Equals("sdh", StringComparison.OrdinalIgnoreCase)
                || token.Equals("cc", StringComparison.OrdinalIgnoreCase) || token.Equals("hi", StringComparison.OrdinalIgnoreCase))
            {
                hearingImpaired = true;
            }
            else if (language is null && LanguageCodes.Normalize(token) is { } code)
            {
                language = code;
            }
            else
            {
                break;
            }

            tokens.RemoveAt(tokens.Count - 1);
        }

        return new ParsedSubtitle(string.Join('.', tokens), format, language, forced, isDefault, hearingImpaired);
    }
}
