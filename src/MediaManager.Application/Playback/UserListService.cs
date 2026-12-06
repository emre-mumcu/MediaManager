using MediaManager.Application.Abstractions;
using MediaManager.Application.Media;
using MediaManager.Application.Security;
using MediaManager.Domain.Media;
using MediaManager.Domain.Playback;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Playback;

/// <summary>Kullanıcıya özel liste türü.</summary>
public enum UserListKind
{
    Favorites = 1,
    Watchlist = 2,
}

/// <summary>İzleme geçmişindeki bir satır: kart, son izlenme zamanı (UTC) ve tamamlanma durumu.</summary>
public sealed record HistoryEntry(MediaCard Card, DateTime LastPlayedAt, bool IsPlayed);

/// <summary>İzleme geçmişi sayfası; <c>Page</c> 1'den başlar, <c>PageCount</c> en az 1.</summary>
public sealed record HistoryPage(IReadOnlyList<HistoryEntry> Entries, int Page, int PageCount);

/// <summary>
/// Favoriler, izleme listesi ve izleme geçmişi (İB 9.2, P0 §8). Listeler yalnızca kullanıcının kendisine aittir; her okuma
/// ve yazma erişim ve ebeveyn filtresinden (<see cref="MediaAccess"/>) geçer. Erişimi sonradan kaldırılan öğe listede kalır
/// ama gösterilmez.
/// </summary>
public sealed class UserListService(IMediaDbContext db, ICurrentUser currentUser, MediaAccess access, MediaQueries media, TimeProvider timeProvider)
{
    internal const int MaxListItems = 500;
    internal const int HistoryPageSize = 60;

    /// <summary>Listeye eklenebilen türler: ana içerikler ve bölümler (sezon, ekstra ve fotoğraf değil).</summary>
    private static readonly MediaItemKind[] ListableKinds =
        [MediaItemKind.Movie, MediaItemKind.Series, MediaItemKind.Episode, MediaItemKind.Video];

    /// <summary>Öğeyi listeye ekler veya listeden çıkarır.</summary>
    /// <returns>Öğe kullanıcıya görünmüyor veya listelenemiyorsa <c>false</c>.</returns>
    public async Task<bool> SetAsync(Guid itemId, UserListKind list, bool value, CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        var listable = await items.AnyAsync(
            item => item.Id == itemId && ListableKinds.Contains(item.Kind) && (item.ParentId == null || item.Kind == MediaItemKind.Episode),
            cancellationToken);
        if (!listable)
        {
            return false;
        }

        var userId = currentUser.UserId;
        var data = await db.UserItemData.SingleOrDefaultAsync(d => d.UserId == userId && d.MediaItemId == itemId, cancellationToken);
        if (data is null)
        {
            if (!value)
            {
                return true;
            }

            data = new UserItemData(userId, itemId);
            db.UserItemData.Add(data);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (list == UserListKind.Favorites)
        {
            data.SetFavorite(value, now);
        }
        else
        {
            data.SetWatchlist(value, now);
        }

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Listedeki görünür öğeler, en son eklenen önce.</summary>
    public async Task<IReadOnlyList<MediaCard>> GetAsync(UserListKind list, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        var rows = db.UserItemData.AsNoTracking().Where(d => d.UserId == userId);
        var ids = list == UserListKind.Favorites
            ? await rows.Where(d => d.IsFavorite).OrderByDescending(d => d.FavoriteAddedAt).Select(d => d.MediaItemId).Take(MaxListItems).ToListAsync(cancellationToken)
            : await rows.Where(d => d.InWatchlist).OrderByDescending(d => d.WatchlistAddedAt).Select(d => d.MediaItemId).Take(MaxListItems).ToListAsync(cancellationToken);
        return await InOrderAsync(ids, cancellationToken);
    }

    /// <summary>İzlenen (yarım veya tamamlanmış) öğeler, en son izlenen önce.</summary>
    public async Task<HistoryPage> GetHistoryAsync(int page, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        var items = await access.ItemsAsync(cancellationToken);
        var history = db.UserItemData.AsNoTracking()
            .Where(d => d.UserId == userId && d.LastPlayedAt != null && items.Any(item => item.Id == d.MediaItemId));
        var total = await history.CountAsync(cancellationToken);
        var pageCount = Math.Max(1, (total + HistoryPageSize - 1) / HistoryPageSize);
        page = Math.Clamp(page, 1, pageCount);
        var rows = await history
            .OrderByDescending(d => d.LastPlayedAt)
            .Skip((page - 1) * HistoryPageSize)
            .Take(HistoryPageSize)
            .Select(d => new { d.MediaItemId, d.LastPlayedAt, d.IsPlayed })
            .ToListAsync(cancellationToken);
        var cards = (await media.GetCardsAsync(rows.Select(r => r.MediaItemId).ToList(), cancellationToken)).ToDictionary(card => card.Id);
        var entries = rows
            .Where(r => cards.ContainsKey(r.MediaItemId))
            .Select(r => new HistoryEntry(cards[r.MediaItemId], r.LastPlayedAt!.Value, r.IsPlayed))
            .ToList();
        return new HistoryPage(entries, page, pageCount);
    }

    private async Task<IReadOnlyList<MediaCard>> InOrderAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        var cards = (await media.GetCardsAsync(ids, cancellationToken)).ToDictionary(card => card.Id);
        return ids.Where(cards.ContainsKey).Select(id => cards[id]).ToList();
    }
}
