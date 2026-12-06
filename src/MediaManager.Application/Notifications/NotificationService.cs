using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Notifications;

/// <summary>Gösterilecek bildirim. Metin, <paramref name="MessageKey"/> kaynağının <paramref name="Args"/> ile biçimlenmesidir.</summary>
public sealed record NotificationEntry(
    Guid Id, NotificationType Type, string MessageKey, IReadOnlyList<string> Args, string? LinkUrl, DateTime CreatedAt, bool IsRead);

/// <summary>Zil özeti: okunmamış sayısı ve en yeni bildirimler.</summary>
public sealed record NotificationSummary(int UnreadCount, IReadOnlyList<NotificationEntry> Latest);

/// <summary>
/// Uygulama içi bildirimler (İB 9.3, Database-Design §3.7). Kullanıcı kimliği çağırandan gelir (Static SSR'de oturumdan,
/// Interactive Server'da circuit'in kimlik durumundan); her sorgu yalnızca o kullanıcının kayıtlarını okur ve yazar.
/// </summary>
public sealed class NotificationService(IMediaDbContext db, TimeProvider timeProvider, NotificationNotifier notifier)
{
    internal const int SummarySize = 8;
    internal const int ListSize = 100;

    public async Task<NotificationSummary> GetSummaryAsync(Guid userId, CancellationToken cancellationToken)
    {
        var unread = await db.Notifications.CountAsync(n => n.UserId == userId && n.ReadAt == null, cancellationToken);
        return new NotificationSummary(unread, await ListAsync(userId, SummarySize, cancellationToken));
    }

    /// <summary>En yeni bildirimler (en fazla 100).</summary>
    public Task<IReadOnlyList<NotificationEntry>> ListAsync(Guid userId, CancellationToken cancellationToken) =>
        ListAsync(userId, ListSize, cancellationToken);

    /// <summary>Kullanıcının bütün okunmamış bildirimlerini okundu yapar.</summary>
    /// <returns>İşaretlenen kayıt sayısı.</returns>
    public async Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var count = await db.Notifications
            .Where(n => n.UserId == userId && n.ReadAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(n => n.ReadAt, now), cancellationToken);
        if (count > 0)
        {
            notifier.Notify([userId]);
        }

        return count;
    }

    /// <summary>Tek bildirimi okundu yapar; başka kullanıcının kaydına dokunmaz.</summary>
    public async Task<bool> MarkReadAsync(Guid userId, Guid notificationId, CancellationToken cancellationToken)
    {
        var notification = await db.Notifications.SingleOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, cancellationToken);
        if (notification is null)
        {
            return false;
        }

        if (notification.ReadAt is null)
        {
            notification.MarkRead(timeProvider.GetUtcNow().UtcDateTime);
            await db.SaveChangesAsync(cancellationToken);
            notifier.Notify([userId]);
        }

        return true;
    }

    private async Task<IReadOnlyList<NotificationEntry>> ListAsync(Guid userId, int take, CancellationToken cancellationToken)
    {
        var rows = await db.Notifications.AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .Take(take)
            .Select(n => new { n.Id, n.Type, n.MessageKey, n.ArgsJson, n.LinkUrl, n.CreatedAt, n.ReadAt })
            .ToListAsync(cancellationToken);
        return rows.Select(n => new NotificationEntry(n.Id, n.Type, n.MessageKey, Args(n.ArgsJson), n.LinkUrl, n.CreatedAt, n.ReadAt is not null)).ToList();
    }

    private static IReadOnlyList<string> Args(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
