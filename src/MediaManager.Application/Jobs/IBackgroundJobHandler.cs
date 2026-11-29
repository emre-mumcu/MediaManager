using MediaManager.Domain.Operations;

namespace MediaManager.Application.Jobs;

/// <summary>İşin ilerlemesini bildirir; kalıcı kayıt seyreltilerek yapılır.</summary>
public interface IJobProgress
{
    /// <param name="progress">0–1 arası oran.</param>
    /// <param name="message">Dile bağımsız mesaj (ADR-0031); arayüz biçimler.</param>
    void Report(double progress, JobMessage? message);
}

/// <summary>
/// Belirli bir türdeki arka plan işini yürütür. İşler idempotent olmalıdır: yarıda kesilip yeniden
/// başlatıldığında tutarlı sonuç vermelidir (ADR-0016).
/// </summary>
public interface IBackgroundJobHandler
{
    JobKind Kind { get; }

    /// <summary>İşi yürütür. Başarısızlıkta istisna fırlatır; teknik mesajı işin hata özeti olarak saklanır ve gösterilir (kullanıcı kararı, ADR-0031).</summary>
    Task ExecuteAsync(BackgroundJob job, IJobProgress progress, CancellationToken cancellationToken);
}
