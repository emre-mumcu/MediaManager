using MediaManager.Application.Abstractions;
using MediaManager.Domain.Metadata;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Metadata;

/// <summary>
/// Tür, etiket, kişi ve koleksiyon kayıtları: ada göre (katlanmış) mevcut kayıt kullanılır, yoksa oluşturulur. Aynı ad bir
/// birleştirme turunda tek kayda karşılık gelir.
/// </summary>
internal sealed class MetadataNames(IMediaDbContext db)
{
    private readonly Dictionary<string, Genre> _genres = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Tag> _tags = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Person> _people = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Collection> _collections = new(StringComparer.Ordinal);

    public async Task LoadAsync(IEnumerable<NfoMetadata> documents, CancellationToken cancellationToken)
    {
        var list = documents.ToList();
        var genreKeys = Keys(list.SelectMany(d => d.Genres));
        var tagKeys = Keys(list.SelectMany(d => d.Tags));
        var personKeys = Keys(list.SelectMany(d => d.People.Select(p => p.Name)));
        var collectionKeys = Keys(list.Select(d => d.Collection).OfType<string>());

        foreach (var genre in await db.Genres.Where(g => genreKeys.Contains(g.NormalizedName)).ToListAsync(cancellationToken))
        {
            _genres.TryAdd(genre.NormalizedName, genre);
        }

        foreach (var tag in await db.Tags.Where(t => tagKeys.Contains(t.NormalizedName)).ToListAsync(cancellationToken))
        {
            _tags.TryAdd(tag.NormalizedName, tag);
        }

        foreach (var person in await db.People.Where(p => personKeys.Contains(p.NormalizedName)).OrderBy(p => p.Id).ToListAsync(cancellationToken))
        {
            _people.TryAdd(person.NormalizedName, person);
        }

        foreach (var collection in await db.Collections.Where(c => collectionKeys.Contains(c.NormalizedName)).ToListAsync(cancellationToken))
        {
            _collections.TryAdd(collection.NormalizedName, collection);
        }
    }

    public Genre Genre(string name) =>
        GetOrAdd(_genres, name, key => db.Genres.FirstOrDefault(g => g.NormalizedName == key), () => new Genre(name), entity => db.Genres.Add(entity));

    public Tag Tag(string name) =>
        GetOrAdd(_tags, name, key => db.Tags.FirstOrDefault(t => t.NormalizedName == key), () => new Tag(name), entity => db.Tags.Add(entity));

    public Person Person(string name) =>
        GetOrAdd(_people, name, key => db.People.OrderBy(p => p.Id).FirstOrDefault(p => p.NormalizedName == key), () => new Person(name), entity => db.People.Add(entity));

    public Collection Collection(string name, DateTime nowUtc) =>
        GetOrAdd(_collections, name, key => db.Collections.FirstOrDefault(c => c.NormalizedName == key), () => new Collection(name, nowUtc), entity => db.Collections.Add(entity));

    /// <summary>Türler gibi ayrıca gelen adlar da (gömülü etiket) önceden yüklenmemiş olabilir; o durumda veritabanına bakılır.</summary>
    private static T GetOrAdd<T>(Dictionary<string, T> cache, string name, Func<string, T?> find, Func<T> create, Action<T> add)
        where T : NamedEntity
    {
        var key = NamedEntity.Normalize(name);
        if (cache.TryGetValue(key, out var existing))
        {
            return existing;
        }

        var stored = find(key);
        if (stored is null)
        {
            stored = create();
            add(stored);
        }

        cache[key] = stored;
        return stored;
    }

    private static List<string> Keys(IEnumerable<string> names) =>
        names.Where(name => !string.IsNullOrWhiteSpace(name)).Select(NamedEntity.Normalize).Distinct(StringComparer.Ordinal).ToList();
}
