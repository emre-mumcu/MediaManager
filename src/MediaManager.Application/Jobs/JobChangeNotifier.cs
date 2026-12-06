using Microsoft.Extensions.Logging;

namespace MediaManager.Application.Jobs;

/// <summary>
/// Süreç içi iş değişikliği sinyali (ADR-0023, Architecture §6.3 "İlerleme"): kuyruğa alma, başlama, kaydedilen ilerleme,
/// bitiş, iptal ve yeniden deneme. Arka plan işleri ekranı (Interactive Server) abone olur ve listeyi yeniler. Sinyal
/// yalnızca iş kimliği taşır. Tekil (singleton) kaydedilir.
/// </summary>
public sealed class JobChangeNotifier(ILogger<JobChangeNotifier> logger)
{
    public event Action<Guid>? Changed;

    public void Notify(Guid jobId)
    {
        if (Changed is not { } handlers)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList().Cast<Action<Guid>>())
        {
            try
            {
                handler(jobId);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "İş değişikliği abonesi hata verdi");
            }
        }
    }
}
