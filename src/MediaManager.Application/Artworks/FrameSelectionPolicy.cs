namespace MediaManager.Application.Artworks;

/// <summary>Bir video karesinin parlaklık istatistikleri (0–255 ölçeğinde luma).</summary>
public sealed record FrameStatistics(double MeanLuma, double LumaStandardDeviation);

/// <summary><c>MediaManager:Artwork</c> yapılandırma bölümü (P0 §6).</summary>
public sealed class ArtworkOptions
{
    public const string SectionName = "MediaManager:Artwork";

    /// <summary>Kapak karesinin varsayılan zaman noktası (saniye). Varsayılan: 1. dakika.</summary>
    public int FrameSeconds { get; set; } = 60;
}

/// <summary>
/// Videodan kapak karesi seçimi (P0 §6, Architecture §6.5). Saf mantıktır:
/// hangi zamanların deneneceğini ve bir karenin kullanılabilir olup olmadığını belirler.
/// </summary>
public static class FrameSelectionPolicy
{
    /// <summary>Bu süreden kısa videolarda başlangıç noktası sürenin %10'udur.</summary>
    public static readonly TimeSpan ShortVideoThreshold = TimeSpan.FromMinutes(2);

    /// <summary>Ortalama parlaklığı bunun altındaki kareler siyah sayılır.</summary>
    public const double MinimumMeanLuma = 20;

    /// <summary>Parlaklık sapması bunun altındaki kareler tek renk sayılır (geçiş, jenerik arka planı).</summary>
    public const double MinimumLumaStandardDeviation = 6;

    private static readonly TimeSpan EndMargin = TimeSpan.FromSeconds(1);

    /// <summary>Başlangıç noktası: süre ≥ 2 dk ise yapılandırılmış saniye, değilse sürenin %10'u.</summary>
    public static TimeSpan StartingPoint(TimeSpan duration, int frameSeconds) =>
        duration >= ShortVideoThreshold
            ? Clamp(TimeSpan.FromSeconds(frameSeconds), duration)
            : duration * 0.1;

    /// <summary>Sırasıyla denenecek zamanlar: t0, t0+15 sn, t0+30 sn, t0+60 sn, %25, %50 (tekrarsız, süre içinde).</summary>
    public static IReadOnlyList<TimeSpan> Candidates(TimeSpan duration, int frameSeconds)
    {
        var start = StartingPoint(duration, frameSeconds);
        TimeSpan[] raw =
        [
            start,
            start + TimeSpan.FromSeconds(15),
            start + TimeSpan.FromSeconds(30),
            start + TimeSpan.FromSeconds(60),
            duration * 0.25,
            duration * 0.5,
        ];

        return raw
            .Where(time => time >= TimeSpan.Zero && time < duration - EndMargin)
            .Select(time => TimeSpan.FromMilliseconds(Math.Round(time.TotalMilliseconds)))
            .Distinct()
            .DefaultIfEmpty(TimeSpan.Zero)
            .ToList();
    }

    public static bool IsUsable(FrameStatistics statistics) =>
        statistics.MeanLuma >= MinimumMeanLuma && statistics.LumaStandardDeviation >= MinimumLumaStandardDeviation;

    private static TimeSpan Clamp(TimeSpan time, TimeSpan duration) =>
        time < duration - EndMargin ? time : duration * 0.1;
}
