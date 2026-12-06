using System.Text;
using MediaManager.Domain.Common;

namespace MediaManager.Application.Search;

/// <summary>
/// Kullanıcının arama metnini FTS5 ifadesine çevirir (ADR-0021): metin <see cref="TextFolding.Fold"/> ile katlanır, harf ve rakam
/// dışındaki karakterler ayraç sayılır, her sözcük önek araması olur ve sözcüklerin hepsi aranır (<c>"isik"* "ev"*</c>).
/// FTS5 sözdizimi (tırnak, işleç, sütun filtresi) kullanıcıdan geçemez.
/// </summary>
public static class SearchExpression
{
    /// <summary>Kullanılan en fazla sözcük.</summary>
    public const int MaxTerms = 8;

    /// <summary>Arama metninin en fazla uzunluğu.</summary>
    public const int MaxQueryLength = 200;

    /// <summary>Katlanmış sözcükler; aranacak bir şey yoksa boş.</summary>
    public static IReadOnlyList<string> Terms(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var folded = TextFolding.Fold(query.Length > MaxQueryLength ? query[..MaxQueryLength] : query);
        var terms = new List<string>();
        var current = new StringBuilder();
        foreach (var character in folded.Append(' '))
        {
            if (char.IsLetterOrDigit(character))
            {
                current.Append(character);
                continue;
            }

            if (current.Length > 0 && terms.Count < MaxTerms)
            {
                var term = current.ToString();
                if (!terms.Contains(term, StringComparer.Ordinal))
                {
                    terms.Add(term);
                }
            }

            current.Clear();
        }

        return terms;
    }

    /// <summary>FTS5 MATCH ifadesi; aranacak sözcük yoksa <see langword="null"/>.</summary>
    public static string? Build(string? query)
    {
        var terms = Terms(query);
        return terms.Count == 0 ? null : string.Join(' ', terms.Select(term => $"\"{term}\"*"));
    }

    /// <summary>İndekslenecek metin: parçalar katlanıp boşlukla birleştirilir.</summary>
    public static string Document(IEnumerable<string?> parts) =>
        string.Join(' ', parts.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => TextFolding.Fold(part!)));
}
