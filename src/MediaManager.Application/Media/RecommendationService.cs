using MediaManager.Application.Abstractions;
using MediaManager.Application.Security;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Media;

/// <summary>
/// Basit yerel öneriler (İB 9.4, P0 §9): yalnızca kullanıcının kendi izleme verisinden çalışır, dışarıya istek yoktur.
/// <list type="number">
/// <item>Tat profili: izlenen, yarıda bırakılan veya favoriye eklenen film/dizilerin türleri (bölümlerde dizinin türleri);
/// her tür kaç içerikte geçtiğine göre ağırlıklanır, en güçlü <see cref="ProfileGenres"/> tür alınır.</item>
/// <item>Aday: kullanıcının görebildiği, hiç başlamadığı film ve diziler (dizide hiçbir bölümü oynatılmamış).</item>
/// <item>Sıra: eşleşen türlerin ağırlık toplamı, sonra en yeni eklenen.</item>
/// </list>
/// İzleme verisi yoksa öneri yoktur (ana sayfada şerit gösterilmez).
/// </summary>
public sealed class RecommendationService(IMediaDbContext db, ICurrentUser currentUser, MediaAccess access, MediaQueries media)
{
    internal const int ProfileGenres = 5;
    internal const int CandidatePool = 200;

    public async Task<IReadOnlyList<MediaCard>> GetForYouAsync(int take, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        var items = await access.ItemsAsync(cancellationToken);

        // Kullanıcının ilgilendiği ana içerikler (bölüm → dizi).
        var engaged = await db.UserItemData.AsNoTracking()
            .Where(d => d.UserId == userId && (d.IsPlayed || d.IsFavorite || d.PositionTicks > 0))
            .Join(db.MediaItems, d => d.MediaItemId, item => item.Id, (d, item) => item.SeriesId ?? item.Id)
            .Distinct()
            .ToListAsync(cancellationToken);
        if (engaged.Count == 0)
        {
            return [];
        }

        var weights = (await db.MediaItems.AsNoTracking()
                .Where(item => engaged.Contains(item.Id))
                .SelectMany(item => item.Genres.Select(genre => genre.Id))
                .ToListAsync(cancellationToken))
            .GroupBy(id => id)
            .OrderByDescending(group => group.Count())
            .Take(ProfileGenres)
            .ToDictionary(group => group.Key, group => group.Count());
        if (weights.Count == 0)
        {
            return [];
        }

        var genreIds = weights.Keys.ToList();
        var started = db.UserItemData.Where(d => d.UserId == userId && (d.IsPlayed || d.PositionTicks > 0 || d.LastPlayedAt != null));
        var candidates = await items
            .Where(item => item.ParentId == null && (item.Kind == MediaItemKind.Movie || item.Kind == MediaItemKind.Series))
            .Where(item => !engaged.Contains(item.Id))
            .Where(item => !started.Any(d => d.MediaItemId == item.Id))
            .Where(item => item.Kind != MediaItemKind.Series
                || !db.MediaItems.Any(episode => episode.SeriesId == item.Id && started.Any(d => d.MediaItemId == episode.Id)))
            .Where(item => item.Genres.Any(genre => genreIds.Contains(genre.Id)))
            .OrderByDescending(item => item.Genres.Count(genre => genreIds.Contains(genre.Id)))
            .ThenByDescending(item => item.DateAdded)
            .Take(CandidatePool)
            .Select(item => new { item.Id, item.DateAdded, Genres = item.Genres.Where(genre => genreIds.Contains(genre.Id)).Select(genre => genre.Id).ToList() })
            .ToListAsync(cancellationToken);

        var ranked = candidates
            .OrderByDescending(c => c.Genres.Sum(id => weights[id]))
            .ThenByDescending(c => c.DateAdded)
            .Take(take)
            .Select(c => c.Id)
            .ToList();
        var cards = (await media.GetCardsAsync(ranked, cancellationToken)).ToDictionary(card => card.Id);
        return ranked.Where(cards.ContainsKey).Select(id => cards[id]).ToList();
    }
}
