using MediaManager.Application.Search;
using MediaManager.Domain.Media;
using MediaManager.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Infrastructure.Search;

/// <summary>
/// <c>search_index</c> FTS5 tablosunun satırları (Architecture §6.8): katlanmış başlık, orijinal başlık, yıl, kişiler, türler,
/// etiketler; galeri öğelerinde albüm (klasör) adları. Sezonlar indekslenmez. Satırlar öğe kimliğine göre silinip yeniden yazılır;
/// silinmiş öğenin satırı yalnızca silinir.
/// </summary>
internal static class SearchDocuments
{
    internal const string Table = "search_index";
    private const int ChunkSize = 500;

    public static async Task UpdateAsync(MediaDbContext context, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        foreach (var chunk in itemIds.Distinct().Chunk(ChunkSize))
        {
            var rows = await LoadAsync(context, context.MediaItems.AsNoTracking().Where(item => chunk.Contains(item.Id)), cancellationToken);
            var keys = System.Text.Json.JsonSerializer.Serialize(chunk.Select(Key));
            await context.Database.ExecuteSqlRawAsync($"DELETE FROM {Table} WHERE item_id IN (SELECT value FROM json_each({{0}}))", [keys], cancellationToken);
            await InsertAsync(context, rows, cancellationToken);
        }
    }

    /// <summary>İndeksi baştan kurar.</summary>
    public static async Task<int> RebuildAsync(MediaDbContext context, CancellationToken cancellationToken)
    {
        await context.Database.ExecuteSqlRawAsync($"DELETE FROM {Table}", cancellationToken);
        var ids = await context.MediaItems.AsNoTracking().OrderBy(item => item.Id).Select(item => item.Id).ToListAsync(cancellationToken);
        var count = 0;
        foreach (var chunk in ids.Chunk(ChunkSize))
        {
            var rows = await LoadAsync(context, context.MediaItems.AsNoTracking().Where(item => chunk.Contains(item.Id)), cancellationToken);
            count += await InsertAsync(context, rows, cancellationToken);
        }

        return count;
    }

    /// <summary>Kimlik metni: indeksten okunurken <see cref="Guid.Parse(string)"/> ile çözülür.</summary>
    internal static string Key(Guid id) => id.ToString("D");

    private sealed record Row(Guid Id, MediaItemKind Kind, Guid LibraryId, string Text);

    private static async Task<List<Row>> LoadAsync(MediaDbContext context, IQueryable<MediaItem> items, CancellationToken cancellationToken)
    {
        var sources = await items
            .Where(item => item.Kind != MediaItemKind.Season)
            .Select(item => new
            {
                item.Id,
                item.Kind,
                item.LibraryId,
                item.Title,
                item.OriginalTitle,
                item.Year,
                Genres = item.Genres.Select(genre => genre.Name).ToList(),
                Tags = item.Tags.Select(tag => tag.Name).ToList(),
                People = item.People.Select(link => context.People.Where(person => person.Id == link.PersonId).Select(person => person.Name).FirstOrDefault()).ToList(),
                Paths = item.Kind == MediaItemKind.Photo || (item.Kind == MediaItemKind.Video && item.DateTaken != null)
                    ? item.Files.Select(file => file.RelativePath).ToList()
                    : new List<string>(),
            })
            .ToListAsync(cancellationToken);

        return sources.Select(source => new Row(
                source.Id,
                source.Kind,
                source.LibraryId,
                SearchExpression.Document(
                    new[] { source.Title, source.OriginalTitle, source.Year?.ToString(System.Globalization.CultureInfo.InvariantCulture) }
                        .Concat(source.People)
                        .Concat(source.Genres)
                        .Concat(source.Tags)
                        .Concat(source.Paths.Select(path => Path.GetDirectoryName(path))
                            .SelectMany(directory => (directory ?? string.Empty).Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries))
                            .Distinct(StringComparer.OrdinalIgnoreCase)))))
            .Where(row => row.Text.Length > 0)
            .ToList();
    }

    private static async Task<int> InsertAsync(MediaDbContext context, List<Row> rows, CancellationToken cancellationToken)
    {
        foreach (var row in rows)
        {
            await context.Database.ExecuteSqlRawAsync(
                $"INSERT INTO {Table} (item_id, kind, library_id, text) VALUES ({{0}}, {{1}}, {{2}}, {{3}})",
                [Key(row.Id), (int)row.Kind, Key(row.LibraryId), row.Text],
                cancellationToken);
        }

        return rows.Count;
    }
}
