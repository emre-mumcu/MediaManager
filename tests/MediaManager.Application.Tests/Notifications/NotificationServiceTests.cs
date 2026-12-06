using MediaManager.Application.Accounts;
using MediaManager.Application.Notifications;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Application.Tests.Notifications;

/// <summary>Bildirimler (İB 9.3): kullanıcıya özel okuma ve işaretleme, canlı sinyal.</summary>
public sealed class NotificationServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Summary_counts_unread_and_lists_newest_first_for_the_user_only()
    {
        using var database = await TestDatabase.CreateAsync();
        var alice = await database.CreateUserAsync();
        var bob = await database.CreateUserAsync();
        Guid bobsId;
        await using (var context = database.CreateContext())
        {
            context.Notifications.Add(Create(alice, Now, "[\"Filmler\",\"Arşiv\"]"));
            context.Notifications.Add(Create(alice, Now.AddMinutes(1), null));
            var bobs = Create(bob, Now, null);
            bobsId = bobs.Id;
            context.Notifications.Add(bobs);
            await context.SaveChangesAsync(Ct);
        }

        var signals = new List<Guid>();
        await using var check = database.CreateContext();
        var service = Service(check, signals);

        var summary = await service.GetSummaryAsync(alice, Ct);
        Assert.Equal(2, summary.UnreadCount);
        Assert.Equal([Now.AddMinutes(1), Now], summary.Latest.Select(e => e.CreatedAt));
        Assert.Equal(["Filmler", "Arşiv"], summary.Latest[1].Args);

        // Başka kullanıcının bildirimi işaretlenemez.
        Assert.False(await service.MarkReadAsync(alice, bobsId, Ct));
        Assert.Equal(1, (await service.GetSummaryAsync(bob, Ct)).UnreadCount);

        Assert.True(await service.MarkReadAsync(alice, summary.Latest[0].Id, Ct));
        Assert.Equal(1, (await service.GetSummaryAsync(alice, Ct)).UnreadCount);
        Assert.Equal(1, await service.MarkAllReadAsync(alice, Ct));
        Assert.Equal(0, await service.MarkAllReadAsync(alice, Ct));
        Assert.Equal(0, (await service.GetSummaryAsync(alice, Ct)).UnreadCount);
        Assert.Equal(1, (await service.GetSummaryAsync(bob, Ct)).UnreadCount);
        Assert.Equal([alice, alice], signals);
    }

    [Fact]
    public async Task New_device_sign_in_signals_the_user()
    {
        using var database = await TestDatabase.CreateAsync();
        var alice = await database.CreateUserAsync();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var signals = new List<Guid>();
        var notifier = Notifier(signals);
        await using var context = database.CreateContext();
        var sessions = new SessionService(context, cache, new FixedTimeProvider(Now), notifier);

        await sessions.StartAsync(alice, new ClientInfo("192.168.1.5", "Mozilla/5.0 (Windows NT 10.0) Edg/120", null), Ct);
        Assert.Empty(signals); // ilk cihaz bildirilmez
        await sessions.StartAsync(alice, new ClientInfo("192.168.1.6", "Mozilla/5.0 (Android 14) Chrome/120", null), Ct);

        Assert.Equal([alice], signals);
        Assert.Equal(1, (await Service(context, []).GetSummaryAsync(alice, Ct)).UnreadCount);
    }

    private static Notification Create(Guid userId, DateTime at, string? args) =>
        Notification.Create(userId, NotificationType.SourceStatusChanged, "Notification.SourceOffline", args, "libraries", at);

    private static NotificationNotifier Notifier(List<Guid> signals)
    {
        var notifier = new NotificationNotifier(NullLogger<NotificationNotifier>.Instance);
        notifier.Changed += signals.Add;
        return notifier;
    }

    private static NotificationService Service(MediaDbContext context, List<Guid> signals) =>
        new(context, new FixedTimeProvider(Now), Notifier(signals));
}
