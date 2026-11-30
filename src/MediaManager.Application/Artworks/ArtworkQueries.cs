using MediaManager.Application.Abstractions;
using MediaManager.Application.Security;
using MediaManager.Domain.Artworks;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Artworks;

/// <summary>Sunulacak bir görsel dosyası.</summary>
/// <param name="FullPath">Cache dizinindeki tam yol.</param>
/// <param name="Version">ETag ve <c>?v=</c> değeri.</param>
/// <param name="LastModifiedUtc">Görselin üretildiği zaman.</param>
public sealed record ArtworkFile(string FullPath, int Version, DateTime LastModifiedUtc);

/// <summary>
/// Görsel dosyasını bulur (Architecture §6.5). Cache yolu veritabanından gelir; yine de cache kökü dışına
/// çıkmadığı doğrulanır. Öğe kullanıcıya görünmüyorsa (ADR-0015) görsel "yok" sayılır.
/// </summary>
public sealed class ArtworkQueries(IMediaDbContext db, AppPaths paths, MediaAccess access)
{
    public async Task<ArtworkFile?> FindAsync(Guid mediaItemId, ArtworkType type, CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        var artwork = await db.Artworks
            .AsNoTracking()
            .Where(a => a.MediaItemId == mediaItemId && a.Type == type && items.Any(item => item.Id == a.MediaItemId))
            .Select(a => new { a.CachePath, a.Version, a.CreatedAt })
            .SingleOrDefaultAsync(cancellationToken);
        if (artwork is null)
        {
            return null;
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(paths.Cache)) + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(Path.Join(root, artwork.CachePath));
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
        {
            return null;
        }

        return new ArtworkFile(fullPath, artwork.Version, artwork.CreatedAt);
    }
}
