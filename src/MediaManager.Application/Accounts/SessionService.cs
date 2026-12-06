using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Domain.Accounts;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace MediaManager.Application.Accounts;

/// <summary>Girişin yapıldığı istemci: IP, tarayıcı ve (varsa) kalıcı cihaz çerezindeki kimlik.</summary>
public sealed record ClientInfo(string? IpAddress, string? UserAgent, Guid? DeviceId);

/// <summary>
/// Aktif oturumlar sayfasındaki satır. <c>IsNewDevice</c>: cihaz son <see cref="SessionService.NewDeviceWindow"/> içinde ilk kez
/// görüldü.
/// </summary>
public sealed record SessionInfo(Guid Id, string DeviceName, string? IpAddress, DateTime CreatedAt, DateTime LastSeenAt, bool IsCurrent, bool IsNewDevice);

/// <summary>
/// Sunucu tarafı oturumlar (ADR-0014, Architecture §5.2). Kimlik çerezindeki oturum kimliği her istekte doğrulanır; sonuç
/// <see cref="ValidationCacheDuration"/> boyunca bellekte tutulur. Aynı süreçteki iptal önbelleği hemen temizler; başka bir
/// cihazdaki oturum en geç bu süre içinde düşer (Phase 5 kabul kriteri 7).
/// </summary>
public sealed class SessionService(IMediaDbContext db, IMemoryCache cache, TimeProvider timeProvider, Notifications.NotificationNotifier? notifier = null)
{
    public static readonly TimeSpan ValidationCacheDuration = TimeSpan.FromSeconds(60);

    /// <summary>Oturumlar sayfasında "Yeni cihaz" rozeti bu süre içinde ilk kez görülen cihazlara gösterilir.</summary>
    public static readonly TimeSpan NewDeviceWindow = TimeSpan.FromDays(30);

    /// <summary>Yeni cihaz bildiriminin kaynak anahtarı (UiText).</summary>
    public const string NewDeviceMessageKey = "Notification.NewDeviceSignIn";

    /// <summary>
    /// Girişte oturum açar; cihaz tanınıyorsa (aynı kullanıcının cihaz çerezi) ona bağlanır, yoksa yeni cihaz kaydedilir.
    /// Kullanıcının daha önce başka cihazı varsa yeni cihaz için bildirim yazılır (Architecture §5.3); ilk giriş bildirilmez.
    /// </summary>
    public async Task<(Guid SessionId, Guid DeviceId)> StartAsync(Guid userId, ClientInfo client, CancellationToken cancellationToken)
    {
        var newDeviceNotified = false;
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var device = client.DeviceId is { } knownId
            ? await db.UserDevices.SingleOrDefaultAsync(d => d.Id == knownId && d.UserId == userId, cancellationToken)
            : null;
        if (device is null)
        {
            device = new UserDevice(userId, DeviceNames.FromUserAgent(client.UserAgent), now);
            if (await db.UserDevices.AnyAsync(d => d.UserId == userId, cancellationToken))
            {
                db.Notifications.Add(Notification.Create(
                    userId,
                    NotificationType.NewDeviceSignIn,
                    NewDeviceMessageKey,
                    JsonSerializer.Serialize(new[] { device.Name, client.IpAddress ?? "?" }),
                    "account/sessions",
                    now));
                newDeviceNotified = true;
            }

            db.UserDevices.Add(device);
        }
        else
        {
            device.Seen(now);
        }

        var session = new UserSession(userId, device.Id, client.IpAddress, now);
        db.UserSessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);
        if (newDeviceNotified)
        {
            notifier?.Notify([userId]);
        }

        return (session.Id, device.Id);
    }

    /// <summary>Oturum bu kullanıcıya ait, iptal edilmemiş ve süresi dolmamışsa geçerlidir; etkinlik en fazla 5 dakikada bir yazılır.</summary>
    public async Task<bool> IsValidAsync(Guid sessionId, Guid userId, string? ipAddress, CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey(sessionId), out bool cached))
        {
            return cached;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var session = await db.UserSessions.SingleOrDefaultAsync(s => s.Id == sessionId, cancellationToken);
        var valid = session is not null && session.UserId == userId && session.IsActive(now);
        if (valid && session!.Touch(now, ipAddress))
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        cache.Set(CacheKey(sessionId), valid, ValidationCacheDuration);
        return valid;
    }

    public async Task<IReadOnlyList<SessionInfo>> ListAsync(Guid userId, Guid currentSessionId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var sessions = await db.UserSessions.AsNoTracking()
            .Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now)
            .OrderByDescending(s => s.LastSeenAt)
            .ToListAsync(cancellationToken);
        var deviceIds = sessions.Where(s => s.DeviceId is not null).Select(s => s.DeviceId!.Value).Distinct().ToList();
        var devices = await db.UserDevices.AsNoTracking()
            .Where(d => deviceIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, cancellationToken);

        return sessions
            .Select(s => new SessionInfo(
                s.Id,
                s.DeviceId is { } deviceId && devices.TryGetValue(deviceId, out var device) ? device.Name : "?",
                s.IpAddress,
                s.CreatedAt,
                s.LastSeenAt,
                s.Id == currentSessionId,
                s.DeviceId is { } id && devices.TryGetValue(id, out var known) && now - known.FirstSeenAt < NewDeviceWindow))
            .OrderByDescending(s => s.IsCurrent)
            .ToList();
    }

    /// <summary>Kullanıcının kendi oturumunu kapatır; başka bir kullanıcının oturumu kapatılamaz.</summary>
    public async Task<bool> RevokeAsync(Guid userId, Guid sessionId, string? ipAddress, CancellationToken cancellationToken)
    {
        var session = await db.UserSessions.SingleOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId, cancellationToken);
        if (session is null || session.RevokedAt is not null)
        {
            return false;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        session.Revoke(now);
        db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.SessionRevoked, now, userId, "UserSession", sessionId.ToString(), ipAddress));
        await db.SaveChangesAsync(cancellationToken);
        cache.Remove(CacheKey(sessionId));
        return true;
    }

    /// <summary>Geçerli oturum dışındaki bütün oturumları kapatır (ör. parola değişimi).</summary>
    /// <returns>Kapatılan oturum sayısı.</returns>
    public async Task<int> RevokeOthersAsync(Guid userId, Guid currentSessionId, string? ipAddress, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var others = await db.UserSessions
            .Where(s => s.UserId == userId && s.Id != currentSessionId && s.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var session in others)
        {
            session.Revoke(now);
            cache.Remove(CacheKey(session.Id));
        }

        if (others.Count > 0)
        {
            db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.SessionRevoked, now, userId, "UserSession", "others", ipAddress));
            await db.SaveChangesAsync(cancellationToken);
        }

        return others.Count;
    }

    /// <summary>
    /// Kullanıcının bütün oturumlarını kapatır (yönetici pasifleştirme veya parola sıfırlama). <paramref name="actorUserId"/>
    /// işlemi yapan yöneticidir.
    /// </summary>
    public async Task<int> RevokeAllAsync(Guid userId, Guid actorUserId, string? ipAddress, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var sessions = await db.UserSessions.Where(s => s.UserId == userId && s.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var session in sessions)
        {
            session.Revoke(now);
            cache.Remove(CacheKey(session.Id));
        }

        if (sessions.Count > 0)
        {
            db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.SessionRevoked, now, actorUserId, "User", userId.ToString(), ipAddress));
            await db.SaveChangesAsync(cancellationToken);
        }

        return sessions.Count;
    }

    private static string CacheKey(Guid sessionId) => $"mm:session:{sessionId:N}";
}
