using MediaManager.Domain.Playback;

namespace MediaManager.Application.Playback;

/// <summary><c>MediaManager:Playback</c> yapılandırma bölümü (P0 §7: eşikler koda gömülmez).</summary>
public sealed class PlaybackOptions
{
    public const string SectionName = "MediaManager:Playback";

    /// <summary>Bu yüzdenin altında izlenen içerik "Devam Et"e eklenmez. Varsayılan 5.</summary>
    public double ResumeMinimumPercent { get; set; } = 5;

    /// <summary>Bu yüzdeye ulaşan içerik izlendi sayılır. Varsayılan 90.</summary>
    public double CompletedPercent { get; set; } = 90;

    public WatchThresholds ToThresholds() => new(ResumeMinimumPercent / 100, CompletedPercent / 100);
}
