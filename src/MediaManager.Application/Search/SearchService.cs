using MediaManager.Application.Abstractions;
using MediaManager.Application.Media;
using MediaManager.Application.Security;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Search;

/// <summary>Arama sonuç sıralaması.</summary>
public enum SearchSort
{
    Relevance,
    Title,
    Year,
    DateAdded,
}

/// <summary>Bir türün sonuçları: toplam ve gösterilen kartlar.</summary>
public sealed record SearchGroup(MediaItemKind Kind, int Total, IReadOnlyList<MediaCard> Items);

/// <summary>Kişi sonucu.</summary>
public sealed record PersonResult(Guid Id, string Name);

/// <summary>Arama sonucu; arama metni boşsa <see cref="IsEmptyQuery"/>.</summary>
public sealed record SearchResults(string Query, bool IsEmptyQuery, IReadOnlyList<SearchGroup> Groups, IReadOnlyList<PersonResult> People)
{
    public int Total => Groups.Sum(group => group.Total) + People.Count;
}

/// <summary>
/// Global arama (İB 9.1, ADR-0021): FTS5 eşleşmeleri erişim ve ebeveyn filtresiyle (<see cref="MediaAccess"/>) kesiştirilir. Sezonlar ve
/// ekstralar listelenmez. Türkçe ve Almanca karakterler katlanır ("ışık" = "isik", "Straße" = "strasse", "Müller" = "muller").
/// </summary>
public sealed class SearchService(ISearchIndex index, IMediaDbContext db, MediaAccess access, MediaQueries media)
{
    /// <summary>İndeksten alınan en fazla eşleşme.</summary>
    public const int MaxMatches = 1000;

    /// <summary>Tür seçilmemişken her türden gösterilen kart.</summary>
    public const int GroupPreview = 18;

    public const int MaxPeople = 24;

    private static readonly MediaItemKind[] Kinds = [MediaItemKind.Movie, MediaItemKind.Series, MediaItemKind.Episode, MediaItemKind.Video, MediaItemKind.Photo];

    public async Task<SearchResults> SearchAsync(string? query, MediaItemKind? kind, SearchSort sort, CancellationToken cancellationToken)
    {
        var text = query?.Trim() ?? string.Empty;
        if (SearchExpression.Build(text) is not { } expression)
        {
            return new SearchResults(text, true, [], []);
        }

        var ranked = await index.MatchAsync(expression, MaxMatches, cancellationToken);
        var visible = (await access.ItemsAsync(cancellationToken))
            .Where(item => ranked.Contains(item.Id) && item.Kind != MediaItemKind.Season && (item.ParentId == null || item.Kind == MediaItemKind.Episode));
        if (kind is { } selected)
        {
            visible = visible.Where(item => item.Kind == selected);
        }

        var rows = await visible.Select(item => new { item.Id, item.Kind, item.SortTitle, item.Year, item.DateAdded }).ToListAsync(cancellationToken);
        var rank = ranked.Select((id, position) => (id, position)).ToDictionary(pair => pair.id, pair => pair.position);
        var ordered = sort switch
        {
            SearchSort.Title => rows.OrderBy(row => row.SortTitle, StringComparer.Create(System.Globalization.CultureInfo.CurrentCulture, true)),
            SearchSort.Year => rows.OrderByDescending(row => row.Year ?? int.MinValue).ThenBy(row => rank[row.Id]),
            SearchSort.DateAdded => rows.OrderByDescending(row => row.DateAdded),
            _ => rows.OrderBy(row => rank[row.Id]),
        };

        // Bütün grupların kartları tek sorguyla alınır (İB 11.1: grup başına sorgu, hedef ölçekte p95'i 200 ms üstüne çıkarıyordu).
        var selection = ordered.GroupBy(row => row.Kind).OrderBy(group => Array.IndexOf(Kinds, group.Key))
            .Select(group => (group.Key, Count: group.Count(), Ids: group.Select(row => row.Id).Take(kind is null ? GroupPreview : MaxMatches).ToList()))
            .ToList();
        var cards = (await media.GetCardsAsync(selection.SelectMany(group => group.Ids).ToList(), cancellationToken)).ToDictionary(card => card.Id);
        var groups = selection.Select(group => new SearchGroup(group.Key, group.Count, group.Ids.Where(cards.ContainsKey).Select(id => cards[id]).ToList())).ToList();

        var people = kind is null ? await PeopleAsync(text, cancellationToken) : [];
        return new SearchResults(text, false, groups, people);
    }

    /// <summary>Adı bütün sözcükleri içeren ve görülebilen bir içerikte yer alan kişiler.</summary>
    private async Task<IReadOnlyList<PersonResult>> PeopleAsync(string query, CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        var people = db.People.AsNoTracking();
        foreach (var term in SearchExpression.Terms(query))
        {
            people = people.Where(person => person.NormalizedName.Contains(term));
        }

        // Ad filtresi önce, erişim denetimi (EXISTS) sonra: SQLite koşulları yazıldığı sırayla değerlendirir.
        return await people.Where(person => db.MediaPeople.Any(link => link.PersonId == person.Id && items.Any(item => item.Id == link.MediaItemId)))
            .OrderBy(person => person.Name).Take(MaxPeople).Select(person => new PersonResult(person.Id, person.Name)).ToListAsync(cancellationToken);
    }
}
