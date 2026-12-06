using Microsoft.Extensions.Logging;

namespace MediaManager.Application.Notifications;

/// <summary>
/// Süreç içi bildirim sinyali (ADR-0023): bir kullanıcının bildirimleri değişince (yeni kayıt, okundu işareti) aboneler
/// — bildirim zili gibi Interactive Server bileşenleri — haberdar edilir. Sinyal yalnızca kullanıcı kimliği taşır; içerik
/// aboneler tarafından yetkili sorgularla okunur. Tekil (singleton) kaydedilir.
/// </summary>
public sealed class NotificationNotifier(ILogger<NotificationNotifier> logger)
{
    /// <summary>Bildirimleri değişen kullanıcı.</summary>
    public event Action<Guid>? Changed;

    /// <summary>Kullanıcıların abonelerine haber verir; bir abonenin hatası diğerlerini ve yazanı etkilemez.</summary>
    public void Notify(IEnumerable<Guid> userIds)
    {
        if (Changed is not { } handlers)
        {
            return;
        }

        foreach (var userId in userIds.Distinct())
        {
            foreach (var handler in handlers.GetInvocationList().Cast<Action<Guid>>())
            {
                try
                {
                    handler(userId);
                }
                catch (Exception exception)
                {
                    logger.LogWarning(exception, "Bildirim abonesi hata verdi");
                }
            }
        }
    }
}
