using MediaManager.Application.Abstractions;

namespace MediaManager.Application.Playback;

/// <summary>Kalite profili (Architecture §6.7): <c>MaxHeight</c> <see langword="null"/> ise "Orijinal".</summary>
public sealed record QualityProfile(string Key, int? MaxHeight, int BitrateKbps);

/// <summary>
/// Dönüştürme profilleri (Architecture §6.7, İB 7.5): Orijinal, 1080p 10 Mbps, 720p 4 Mbps, 480p 1,5 Mbps. Sınır (kullanıcının seçtiği
/// kalite ile hesabın bit hızı sınırının küçüğü) varsa sınıra sığan en yüksek profil seçilir; hiçbiri sığmıyorsa 480p sınırın bit hızıyla.
/// Sınır yoksa kaynak çözünürlüğünde, H.264 HEVC'den daha az verimli olduğu için kaynağın 1,5 katı (4–40 Mbps).
/// </summary>
public static class TranscodeProfiles
{
    public const int MinimumOriginalKbps = 4_000;
    public const int MaximumOriginalKbps = 40_000;

    /// <summary>Kaynak bit hızı bilinmiyorsa "Orijinal" için varsayılan.</summary>
    public const int DefaultOriginalKbps = 20_000;

    /// <summary>Oynatıcının kalite seçenekleri, yüksekten düşüğe.</summary>
    public static readonly IReadOnlyList<QualityProfile> Choices =
    [
        new("1080p", 1080, 10_000),
        new("720p", 720, 4_000),
        new("480p", 480, 1_500),
    ];

    /// <param name="sourceBitrate">Kaynağın toplam bit hızı (bit/sn).</param>
    /// <param name="limitKbps">Etkin sınır (kbps); yoksa <see langword="null"/>.</param>
    /// <param name="burnInSubtitleIndex">Gömülecek altyazı.</param>
    public static VideoTranscode Choose(long? sourceBitrate, int? limitKbps, int? burnInSubtitleIndex = null)
    {
        if (limitKbps is not { } limit)
        {
            var original = sourceBitrate is { } bits
                ? (int)Math.Clamp(bits * 3 / 2 / 1000, MinimumOriginalKbps, MaximumOriginalKbps)
                : DefaultOriginalKbps;
            return new VideoTranscode(null, original, burnInSubtitleIndex);
        }

        var profile = Choices.FirstOrDefault(p => p.BitrateKbps <= limit);
        return profile is null
            ? new VideoTranscode(Choices[^1].MaxHeight, Math.Max(500, limit), burnInSubtitleIndex)
            : new VideoTranscode(profile.MaxHeight, profile.BitrateKbps, burnInSubtitleIndex);
    }

    /// <summary>Etkin sınır: kullanıcının seçtiği kalite ile hesabın sınırının küçüğü.</summary>
    public static int? EffectiveLimit(int? accountLimitKbps, int? requestedKbps) => (accountLimitKbps, requestedKbps) switch
    {
        ({ } account, { } requested) => Math.Min(account, requested),
        ({ } account, null) => account,
        (null, { } requested) => requested,
        _ => null,
    };
}
