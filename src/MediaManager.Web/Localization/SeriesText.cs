using System.Globalization;
using MediaManager.Web.Resources;
using Microsoft.Extensions.Localization;

namespace MediaManager.Web.Localization;

/// <summary>
/// Sezon ve bölüm etiketleri (İB 6.4a). Sezon ve bölümün adı bilinmeyebilir; arayüz "2. Sezon", "Özel bölümler", "3. Bölüm",
/// "1–2. Bölüm" veya yayın tarihini kullanıcının dilinde gösterir.
/// </summary>
internal static class SeriesText
{
    public static string Season(IStringLocalizer<MediaText> text, int number) =>
        number == Domain.Media.Season.Specials ? text["Series.Specials"] : text["Series.Season", number];

    /// <summary>Bölüm numarası (aralık) veya numara yoksa yayın tarihi.</summary>
    public static string Episode(IStringLocalizer<MediaText> text, int? number, int? numberEnd, DateOnly? airDate) => number switch
    {
        { } start when numberEnd is { } end && end > start => text["Series.EpisodeRange", start, end],
        { } single => text["Series.Episode", single],
        null => airDate?.ToString("d", CultureInfo.CurrentCulture) ?? string.Empty,
    };

    /// <summary>Kısa bölüm kodu (<c>S01 · B02</c>); numarasız bölümde yayın tarihi.</summary>
    public static string Code(IStringLocalizer<MediaText> text, Application.Playback.EpisodeRef episode) =>
        episode.Number is { } number
            ? text["Series.Code", episode.SeasonNumber, number]
            : episode.AirDate?.ToString("d", CultureInfo.CurrentCulture) ?? string.Empty;

    /// <summary>Bölümün adı; adı yoksa bölüm etiketi.</summary>
    public static string EpisodeTitle(IStringLocalizer<MediaText> text, string title, int? number, int? numberEnd, DateOnly? airDate) =>
        title.Length > 0 ? title : Episode(text, number, numberEnd, airDate);
}
