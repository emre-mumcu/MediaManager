using MediaManager.Domain.Operations;

namespace MediaManager.Domain.Tests.Operations;

/// <summary>Uygulama içi bildirim kuralları (Database-Design §3.7).</summary>
public sealed class NotificationTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void New_notification_is_unread_and_keeps_the_first_read_time()
    {
        var notification = Notification.Create(Guid.CreateVersion7(), NotificationType.NewDeviceSignIn, "Notification.NewDeviceSignIn", "[\"Edge\"]", "account/sessions", Now);

        Assert.Null(notification.ReadAt);
        notification.MarkRead(Now.AddMinutes(1));
        notification.MarkRead(Now.AddMinutes(2));
        Assert.Equal(Now.AddMinutes(1), notification.ReadAt);
    }

    [Fact]
    public void Message_key_is_required_and_lengths_are_limited()
    {
        var user = Guid.CreateVersion7();

        Assert.Throws<ArgumentException>(() => Notification.Create(user, NotificationType.NewDeviceSignIn, " ", null, null, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Notification.Create(user, NotificationType.NewDeviceSignIn, new string('k', Notification.MaxMessageKeyLength + 1), null, null, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Notification.Create(user, NotificationType.NewDeviceSignIn, "k", new string('a', Notification.MaxArgsJsonLength + 1), null, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Notification.Create(user, NotificationType.NewDeviceSignIn, "k", null, new string('a', Notification.MaxLinkUrlLength + 1), Now));
    }
}
