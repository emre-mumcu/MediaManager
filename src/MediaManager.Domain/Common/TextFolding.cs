using System.Globalization;
using System.Text;

namespace MediaManager.Domain.Common;

/// <summary>
/// Karşılaştırma ve arama için metni katlar (ADR-0021): büyük/küçük harf, Türkçe noktalı/noktasız i
/// ve aksanlar yok sayılır. Ör. "IŞIK", "Işık", "ışık" ve "isik" → "isik"; "Straße" → "strasse".
/// Yalnızca anahtar üretmek içindir; kullanıcıya gösterilmez.
/// </summary>
public static class TextFolding
{
    public static string Fold(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var builder = new StringBuilder(value.Length);
        foreach (var character in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            switch (character)
            {
                // Türkçe i ailesi kültürden bağımsız olarak tek harfe indirgenir.
                case 'I' or 'ı':
                    builder.Append('i');
                    break;
                case 'ß':
                    builder.Append("ss");
                    break;
                default:
                    builder.Append(char.ToLowerInvariant(character));
                    break;
            }
        }

        return CollapseWhitespace(builder.ToString());
    }

    private static string CollapseWhitespace(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
