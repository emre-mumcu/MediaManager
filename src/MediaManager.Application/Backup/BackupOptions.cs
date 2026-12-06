namespace MediaManager.Application.Backup;

/// <summary>Yedekleme ayarları (<c>MediaManager:Backup</c>; yönetim ekranından değiştirilir, ADR-0034).</summary>
public sealed class BackupOptions
{
    public const string SectionName = "MediaManager:Backup";
    public const int MaxKeepCount = 100;
    public const int MaxIntervalHours = 24 * 30;

    /// <summary>Yedek dizini (ör. harici disk). Boşsa veri dizinindeki <c>Backups</c>.</summary>
    public string? Directory { get; set; }

    /// <summary>Saklanan en fazla yedek sayısı (son N). Varsayılan 7.</summary>
    public int KeepCount { get; set; } = 7;

    /// <summary>Zamanlanmış yedek aralığı (saat); 0 kapalı. Varsayılan 24.</summary>
    public int IntervalHours { get; set; } = 24;
}
