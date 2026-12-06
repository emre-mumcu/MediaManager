using MediaManager.Application.Search;
using MediaManager.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Infrastructure.Search;

/// <summary>SQLite FTS5 arama indeksi (ADR-0021). Sorgu metni parametre olarak gönderilir.</summary>
internal sealed class Fts5SearchIndex(MediaDbContext context) : ISearchIndex
{
    public async Task<IReadOnlyList<Guid>> MatchAsync(string expression, int limit, CancellationToken cancellationToken)
    {
        var keys = await context.Database
            .SqlQueryRaw<string>($"SELECT item_id AS Value FROM {SearchDocuments.Table} WHERE {SearchDocuments.Table} MATCH {{0}} ORDER BY rank LIMIT {{1}}", expression, limit)
            .ToListAsync(cancellationToken);
        return keys.Select(Guid.Parse).ToList();
    }

    public async Task<int> RebuildIfEmptyAsync(CancellationToken cancellationToken)
    {
        var indexed = await context.Database.SqlQueryRaw<int>($"SELECT COUNT(*) AS Value FROM {SearchDocuments.Table}").SingleAsync(cancellationToken);
        if (indexed > 0 || !await context.MediaItems.AnyAsync(cancellationToken))
        {
            return 0;
        }

        return await SearchDocuments.RebuildAsync(context, cancellationToken);
    }
}
