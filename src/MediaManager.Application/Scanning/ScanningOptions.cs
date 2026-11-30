namespace MediaManager.Application.Scanning;

/// <summary><c>MediaManager:Scanning</c> yapılandırma bölümü (Architecture §6.2–6.3).</summary>
public sealed class ScanningOptions
{
    public const string SectionName = "MediaManager:Scanning";

    /// <summary>
    /// Kayıp (<c>Missing</c>) dosyanın silinmeden önce bekletileceği gün sayısı (Database-Design §4). Varsayılan 30. Yönetim
    /// ekranından ayarlanması Phase 10'da.
    /// </summary>
    public int MissingRetentionDays { get; set; } = 30;

    /// <summary>Klasör değişikliklerinden sonra taramanın başlaması için beklenecek sessiz süre (saniye). Varsayılan 30.</summary>
    public int WatcherDebounceSeconds { get; set; } = 30;

    /// <summary>
    /// Zamanlanmış tarama, bakım işi ve klasör izleme açık mı. Varsayılan açık; bellekte çalışan test sunucusu, sahte kütüphane
    /// yollarını gerçek diskte izlemesin diye kapatır.
    /// </summary>
    public bool BackgroundEnabled { get; set; } = true;

    public TimeSpan MissingRetention => TimeSpan.FromDays(MissingRetentionDays);

    public TimeSpan WatcherDebounce => TimeSpan.FromSeconds(WatcherDebounceSeconds);

    /// <summary>Başlangıçta doğrulanır: süreler pozitif olmalı.</summary>
    public bool IsValid() => MissingRetentionDays >= 1 && WatcherDebounceSeconds >= 1;
}
