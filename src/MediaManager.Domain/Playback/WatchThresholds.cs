using MediaManager.Domain.Common;

namespace MediaManager.Domain.Playback;

/// <summary>
/// İzleme eşikleri (P0 §7): <see cref="ResumeMinimum"/> altında ilerleme kaydedilmez; <see cref="Completed"/> ve üstünde
/// içerik izlendi sayılır. Oranlar 0–1 arasıdır; değerler yapılandırmadan gelir.
/// </summary>
public sealed record WatchThresholds
{
    public static readonly WatchThresholds Default = new(0.05, 0.90);

    public WatchThresholds(double resumeMinimum, double completed)
    {
        if (resumeMinimum is <= 0 or >= 1 || completed is <= 0 or > 1 || resumeMinimum >= completed)
        {
            throw new DomainException($"Geçersiz izleme eşikleri: devam {resumeMinimum}, tamamlandı {completed} (0 < devam < tamamlandı ≤ 1 olmalı).");
        }

        ResumeMinimum = resumeMinimum;
        Completed = completed;
    }

    public double ResumeMinimum { get; }

    public double Completed { get; }
}

/// <summary><see cref="UserItemData.ReportProgress"/> sonucunun türü.</summary>
public enum ProgressOutcome
{
    /// <summary>Süre bilinmiyor veya konum geçersiz; değişiklik yok.</summary>
    Ignored,

    /// <summary>İzlenen kısım devam eşiğinin altında; ilerleme temizlendi.</summary>
    BelowResumeThreshold,

    /// <summary>Konum kaydedildi; içerik "Devam Et" listesinde.</summary>
    InProgress,

    /// <summary>İçerik izlendi olarak işaretlendi.</summary>
    Completed,
}
