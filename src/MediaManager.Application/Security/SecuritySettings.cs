using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Application.Users;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace MediaManager.Application.Security;

/// <summary>
/// Güvenlik ayarları (Architecture §5.3). Şimdilik tek ayar: SuperAdmin ve Admin için 2FA zorunluluğu; varsayılan kapalı
/// (kullanıcı kararı, 2026-11-29). Her istekte okunduğu için bellekte tutulur ve değişince hemen yenilenir. Yalnızca
/// SuperAdmin değiştirebilir; arayüzü Phase 10'a kadar kullanıcılar sayfasındadır (kullanıcı kararı, 2026-11-30).
/// </summary>
public sealed class SecuritySettings(IMediaDbContext db, IUserAccounts accounts, ICurrentUser currentUser, IMemoryCache cache, TimeProvider timeProvider)
{
    public const string RequireAdminTwoFactorKey = "Security.RequireAdminTwoFactor";
    private const string CacheKey = "mm:settings:require-admin-2fa";

    public async Task<bool> RequireAdminTwoFactorAsync(CancellationToken cancellationToken) =>
        await cache.GetOrCreateAsync(CacheKey, async _ =>
        {
            var stored = await db.ServerSettings.AsNoTracking()
                .Where(s => s.Key == RequireAdminTwoFactorKey)
                .Select(s => s.ValueJson)
                .SingleOrDefaultAsync(cancellationToken);
            return stored is not null && JsonSerializer.Deserialize<bool>(stored);
        });

    /// <summary>Geçerli kullanıcı SuperAdmin değilse <see langword="false"/> döner ve hiçbir şey değişmez.</summary>
    public async Task<bool> SetRequireAdminTwoFactorAsync(bool required, string? ipAddress, CancellationToken cancellationToken)
    {
        if (await accounts.FindAsync(currentUser.UserId, cancellationToken) is not { Role: AppRoles.SuperAdmin, IsActive: true })
        {
            return false;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var value = JsonSerializer.Serialize(required);
        var setting = await db.ServerSettings.SingleOrDefaultAsync(s => s.Key == RequireAdminTwoFactorKey, cancellationToken);
        if (setting is null)
        {
            db.ServerSettings.Add(new ServerSetting(RequireAdminTwoFactorKey, value, now, currentUser.UserId));
        }
        else
        {
            setting.Update(value, now, currentUser.UserId);
        }

        db.AuditLog.Add(AuditEntry.Create(
            AuditActor.User, AuditActions.SecuritySettingsChanged, now, currentUser.UserId, "ServerSetting", RequireAdminTwoFactorKey, ipAddress, value));
        await db.SaveChangesAsync(cancellationToken);
        cache.Remove(CacheKey);
        return true;
    }
}
