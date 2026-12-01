using MediaManager.Application.Abstractions;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Media;

/// <summary>
/// Dizi hiyerarşisinin bakımı (Database-Design §4): bölümleri silinen sezonlar ve sezonu kalmayan diziler de silinir. Dizinin
/// ekstraları ve izleme verisi cascade ile gider. Bölüm silen işlemler (kayıp dosya temizliği, klasör çıkarma) kayıtlarını
/// kaydettikten sonra çağırır.
/// </summary>
public static class MediaHierarchy
{
    /// <summary>Boş sezonları ve dizileri işaretler (kaydetmez).</summary>
    /// <returns>Silinmek üzere işaretlenen sezon ve dizi sayısı.</returns>
    public static async Task<int> RemoveEmptyContainersAsync(IMediaDbContext db, CancellationToken cancellationToken)
    {
        var empty = await db.MediaItems
            .Where(item =>
                (item.Kind == MediaItemKind.Season && !db.MediaItems.Any(child => child.ParentId == item.Id))
                || (item.Kind == MediaItemKind.Series && !db.MediaItems.Any(child => child.SeriesId == item.Id && child.Kind == MediaItemKind.Episode)))
            .ToListAsync(cancellationToken);
        db.MediaItems.RemoveRange(empty);
        return empty.Count;
    }
}
