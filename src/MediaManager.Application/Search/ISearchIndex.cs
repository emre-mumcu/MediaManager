namespace MediaManager.Application.Search;

/// <summary>
/// Tam metin arama indeksi (ADR-0021; SQLite FTS5 Infrastructure'dadır). İndeks, öğeler kaydedilirken otomatik güncellenir.
/// </summary>
public interface ISearchIndex
{
    /// <summary>İfadeye uyan öğe kimlikleri, en ilgili önce (bm25).</summary>
    Task<IReadOnlyList<Guid>> MatchAsync(string expression, int limit, CancellationToken cancellationToken);

    /// <summary>İndeksi baştan kurar; indeks boşken ve öğe varken (ör. ilk kurulum, yükseltme) başlangıçta çağrılır.</summary>
    Task<int> RebuildIfEmptyAsync(CancellationToken cancellationToken);
}
