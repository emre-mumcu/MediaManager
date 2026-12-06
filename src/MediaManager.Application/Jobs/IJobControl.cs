namespace MediaManager.Application.Jobs;

/// <summary>Arka plan işlerinin yönetici denetimi (İB 9.5). Çalışan işi durdurmak işçiye ulaşmayı gerektirdiği için Infrastructure'da uygulanır.</summary>
public interface IJobControl
{
    /// <summary>
    /// Kuyruktaki veya yarım kalmış işi hemen iptal eder; çalışan işin iptal belirtecini tetikler (işin başlattığı FFmpeg/FFprobe
    /// süreci süreç ağacıyla sonlandırılır) ve iş, işçi durunca <c>Cancelled</c> olur.
    /// </summary>
    /// <returns>İş yoksa veya iptal edilebilir durumda değilse <c>false</c>.</returns>
    Task<bool> CancelAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>Başarısız veya iptal edilmiş işi deneme sayacını sıfırlayarak yeniden kuyruğa alır.</summary>
    /// <returns>İş yoksa veya yeniden alınamıyorsa <c>false</c>.</returns>
    Task<bool> RetryAsync(Guid jobId, CancellationToken cancellationToken);
}
