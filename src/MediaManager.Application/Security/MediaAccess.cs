using MediaManager.Application.Abstractions;
using MediaManager.Application.Users;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace MediaManager.Application.Security;

/// <summary>
/// Kullanıcının rolleri, ebeveyn kontrolü ve akış ayarları (Identity'den). <c>MaxStreamingBitrate</c> kbps; <see langword="null"/> sınırsız (İB 7.2).
/// </summary>
public sealed record AccessProfile(
    IReadOnlyList<string> Roles, int? MaxContentRatingAge, bool HideUnratedContent, bool CanTranscode = true, int? MaxStreamingBitrate = null);

/// <summary>
/// Bir kullanıcının erişim bağlamı (Architecture §6.4, ADR-0015): erişebildiği kütüphaneler ve ebeveyn kontrolü.
/// SuperAdmin ve Admin bütün kütüphanelere erişir ve kütüphaneleri yönetir; ebeveyn filtresi onlara uygulanmaz.
/// <c>CanEditMetadata</c>: metadata düzenleme (Architecture §5.5 K2): SuperAdmin, Admin ve erişebildiği kütüphanelerde FamilyAdmin.
/// </summary>
public sealed record UserAccessContext(
    Guid UserId,
    bool AllLibraries,
    bool CanManageLibraries,
    IReadOnlyList<Guid> LibraryIds,
    int? MaxRatingAge,
    bool HideUnrated,
    bool CanEditMetadata = false,
    bool CanTranscode = true,
    int? MaxStreamingBitrate = null)
{
    /// <summary>Hesap bulunamadı veya pasif: hiçbir içeriğe erişim yok.</summary>
    public static UserAccessContext None(Guid userId) => new(userId, false, false, [], null, false);
}

/// <summary>
/// Erişim kontrolünün tek giriş noktası (ADR-0015). Bütün listeleme, detay, görsel, akış ve ilerleme sorguları
/// <see cref="ItemsAsync"/> veya <see cref="LibrariesAsync"/> ile başlar; erişilemeyen öğe "yok" sayılır (404).
/// Bağlam kullanıcı başına <see cref="CacheDuration"/> boyunca bellekte tutulur.
/// </summary>
public sealed class MediaAccess(IMediaDbContext db, ICurrentUser currentUser, IUserAccounts accounts, IMemoryCache cache)
{
    public static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(60);

    private static readonly string[] AdministratorRoles = [AppRoles.SuperAdmin, AppRoles.Admin];

    private UserAccessContext? _context;

    public async Task<UserAccessContext> GetContextAsync(CancellationToken cancellationToken)
    {
        if (_context is not null)
        {
            return _context;
        }

        var userId = currentUser.UserId;
        _context = await cache.GetOrCreateAsync(CacheKey(userId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            return await LoadAsync(userId, cancellationToken);
        }) ?? UserAccessContext.None(userId);
        return _context;
    }

    /// <summary>Kullanıcının görebileceği öğeler (kütüphane erişimi + ebeveyn filtresi).</summary>
    public async Task<IQueryable<MediaItem>> ItemsAsync(CancellationToken cancellationToken) =>
        Filter(db.MediaItems.AsNoTracking(), db, await GetContextAsync(cancellationToken));

    /// <summary>Kullanıcının görebileceği kütüphaneler.</summary>
    public async Task<IQueryable<MediaLibrary>> LibrariesAsync(CancellationToken cancellationToken)
    {
        var context = await GetContextAsync(cancellationToken);
        var libraries = db.MediaLibraries.AsNoTracking();
        return context.AllLibraries ? libraries : libraries.Where(library => context.LibraryIds.Contains(library.Id));
    }

    public async Task<bool> CanSeeItemAsync(Guid itemId, CancellationToken cancellationToken) =>
        await (await ItemsAsync(cancellationToken)).AnyAsync(item => item.Id == itemId, cancellationToken);

    /// <summary>
    /// Erişim filtresi: kütüphane erişimi ve ebeveyn kontrolü. Yaş sınırı sırası: öğe → üst öğe (ekstranın filmi veya dizisi,
    /// bölümün sezonu) → dizi (sezon ve bölümler) → kütüphane varsayılanı; hiçbiri yoksa öğe "derecelendirilmemiş" sayılır ve <see cref="UserAccessContext.HideUnrated"/> ise gizlenir.
    /// </summary>
    public static IQueryable<MediaItem> Filter(IQueryable<MediaItem> items, IMediaDbContext db, UserAccessContext context)
    {
        if (!context.AllLibraries)
        {
            var libraryIds = context.LibraryIds;
            items = items.Where(item => libraryIds.Contains(item.LibraryId));
        }

        if (context.AllLibraries || (context.MaxRatingAge is null && !context.HideUnrated))
        {
            return items;
        }

        var maxAge = context.MaxRatingAge ?? int.MaxValue;

        // Derecelendirilmemiş öğe: gizlenecekse NULL (karşılaştırma hiçbir zaman doğru olmaz), gösterilecekse 0 yaş.
        int? unratedAge = context.HideUnrated ? null : 0;
        return items.Where(item =>
            (db.ContentRatings.Where(r => r.Id == item.ContentRatingId).Select(r => (int?)r.MinAge).FirstOrDefault()
             ?? db.MediaItems.Where(parent => parent.Id == item.ParentId)
                 .SelectMany(parent => db.ContentRatings.Where(r => r.Id == parent.ContentRatingId))
                 .Select(r => (int?)r.MinAge).FirstOrDefault()
             ?? db.MediaItems.Where(series => series.Id == item.SeriesId)
                 .SelectMany(series => db.ContentRatings.Where(r => r.Id == series.ContentRatingId))
                 .Select(r => (int?)r.MinAge).FirstOrDefault()
             ?? db.MediaLibraries.Where(l => l.Id == item.LibraryId)
                 .SelectMany(l => db.ContentRatings.Where(r => r.Id == l.DefaultContentRatingId))
                 .Select(r => (int?)r.MinAge).FirstOrDefault()
             ?? unratedAge) <= maxAge);
    }

    private async Task<UserAccessContext?> LoadAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await accounts.GetAccessProfileAsync(userId, cancellationToken) is not { } profile)
        {
            return null;
        }

        if (profile.Roles.Any(role => AdministratorRoles.Contains(role, StringComparer.Ordinal)))
        {
            return new UserAccessContext(userId, AllLibraries: true, CanManageLibraries: true, [], null, false, CanEditMetadata: true,
                profile.CanTranscode, profile.MaxStreamingBitrate);
        }

        var libraryIds = await db.UserLibraryAccess.AsNoTracking()
            .Where(access => access.UserId == userId)
            .Select(access => access.LibraryId)
            .ToListAsync(cancellationToken);
        return new UserAccessContext(userId, false, false, libraryIds, profile.MaxContentRatingAge, profile.HideUnratedContent,
            CanEditMetadata: profile.Roles.Contains(AppRoles.FamilyAdmin, StringComparer.Ordinal), profile.CanTranscode, profile.MaxStreamingBitrate);
    }

    /// <summary>Hesap, rol veya kütüphane erişimi değişince bağlamı hemen yeniden yükletir.</summary>
    public static void Invalidate(IMemoryCache cache, Guid userId) => cache.Remove(CacheKey(userId));

    private static string CacheKey(Guid userId) => $"mm:access:{userId:N}";
}
