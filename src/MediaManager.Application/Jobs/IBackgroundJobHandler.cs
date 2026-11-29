using MediaManager.Domain.Operations;

namespace MediaManager.Application.Jobs;

/// <summary>İşin ilerlemesini bildirir; kalıcı kayıt seyreltilerek yapılır.</summary>
public interface IJobProgress
{
    void Report(double progress, string? text);
}

/// <summary>
/// Belirli bir türdeki arka plan işini yürütür. İşler idempotent olmalıdır: yarıda kesilip yeniden
/// başlatıldığında tutarlı sonuç vermelidir (ADR-0016).
/// </summary>
public interface IBackgroundJobHandler
{
    JobKind Kind { get; }

    /// <summary>İşi yürütür. Başarısızlıkta istisna fırlatır; mesajı kullanıcıya özet olarak gösterilir.</summary>
    Task ExecuteAsync(BackgroundJob job, IJobProgress progress, CancellationToken cancellationToken);
}
