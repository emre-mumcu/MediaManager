using MediaManager.Application.Media;

namespace MediaManager.Testing;

/// <summary>Testler için sayfalı kütüphane listesinin bütün sayfaları.</summary>
public static class MediaQueriesExtensions
{
    public static Task<IReadOnlyList<MediaCard>> GetLibraryItemsAsync(this MediaQueries queries, Guid libraryId, CancellationToken cancellationToken) =>
        queries.GetLibraryItemsAsync(libraryId, null, null, cancellationToken);

    public static async Task<IReadOnlyList<MediaCard>> GetLibraryItemsAsync(
        this MediaQueries queries, Guid libraryId, string? genre, string? tag, CancellationToken cancellationToken)
    {
        var all = new List<MediaCard>();
        for (var page = 1; ; page++)
        {
            var result = await queries.GetLibraryPageAsync(libraryId, genre, tag, page, cancellationToken);
            all.AddRange(result.Items);
            if (page >= result.PageCount)
            {
                return all;
            }
        }
    }
}
