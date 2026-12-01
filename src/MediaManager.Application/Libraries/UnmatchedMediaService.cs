using MediaManager.Application.Abstractions;
using MediaManager.Application.Security;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Libraries;

/// <summary>Eşleşmemiş öğe: başlık, kütüphane ve ilk dosyanın tam yolu (yalnızca yöneticiye gösterilir).</summary>
public sealed record UnmatchedItem(Guid Id, string Title, Guid LibraryId, string LibraryName, string? Path, DateTime DateAdded);

/// <summary>Eşleşmemiş içerik listesi; <c>Total</c> listelenenden fazla olabilir.</summary>
public sealed record UnmatchedList(IReadOnlyList<UnmatchedItem> Items, int Total);

/// <summary>
/// Eşleşmemiş içerik (İB 6.7, P0 §9 Unmatched Media): Movies veya TV Shows kütüphanesinde adı ayrıştırılamayan ve genel video
/// olarak eklenen dosyalar. Çevrimiçi eşleştirme yoktur (ADR-0003); yönetici öğeyi elle düzenler ve "eşleşti" işaretler ya da dosyayı
/// yeniden adlandırıp taratır. Yalnızca kütüphane yöneticileri (SuperAdmin, Admin).
/// </summary>
public sealed class UnmatchedMediaService(IMediaDbContext db, MediaAccess access, TimeProvider timeProvider)
{
    /// <summary>Sayfada listelenen en fazla öğe.</summary>
    public const int MaxListed = 500;

    /// <returns>Yetkisiz kullanıcıda <see langword="null"/>.</returns>
    public async Task<UnmatchedList?> ListAsync(CancellationToken cancellationToken)
    {
        if (!await CanManageAsync(cancellationToken))
        {
            return null;
        }

        var unmatched = db.MediaItems.AsNoTracking().Where(i => i.IsUnmatched);
        var total = await unmatched.CountAsync(cancellationToken);
        var rows = await (
                from item in unmatched
                join library in db.MediaLibraries.AsNoTracking() on item.LibraryId equals library.Id
                orderby library.Name, item.SortTitle
                select new
                {
                    item.Id,
                    item.Title,
                    item.LibraryId,
                    LibraryName = library.Name,
                    item.DateAdded,
                    File = item.Files.OrderBy(f => f.PartNumber).Select(f => new { f.LibraryFolderId, f.RelativePath }).FirstOrDefault(),
                })
            .Take(MaxListed)
            .ToListAsync(cancellationToken);

        var folderIds = rows.Where(r => r.File is not null).Select(r => r.File!.LibraryFolderId).Distinct().ToList();
        var folders = await db.LibraryFolders.AsNoTracking().Where(f => folderIds.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.Path, cancellationToken);
        var items = rows.Select(r => new UnmatchedItem(r.Id, r.Title, r.LibraryId, r.LibraryName,
                r.File is { } file && folders.TryGetValue(file.LibraryFolderId, out var root) ? System.IO.Path.Join(root, file.RelativePath) : null,
                r.DateAdded))
            .ToList();
        return new UnmatchedList(items, total);
    }

    /// <summary>Öğeyi eşleşmiş sayar; listeden çıkar. Öğe genel video olarak kalır.</summary>
    /// <returns>Öğe bulunup güncellendiyse <see langword="true"/>.</returns>
    public async Task<bool> MarkMatchedAsync(Guid itemId, CancellationToken cancellationToken)
    {
        if (!await CanManageAsync(cancellationToken))
        {
            return false;
        }

        var item = await db.MediaItems.SingleOrDefaultAsync(i => i.Id == itemId && i.IsUnmatched, cancellationToken);
        if (item is null)
        {
            return false;
        }

        item.SetUnmatched(false, timeProvider.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<bool> CanManageAsync(CancellationToken cancellationToken) =>
        (await access.GetContextAsync(cancellationToken)).CanManageLibraries;
}
