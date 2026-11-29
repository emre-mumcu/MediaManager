using MediaManager.Web.Resources;
using Microsoft.Extensions.Localization;

namespace MediaManager.Web.Localization;

/// <summary>İnsan okunur süre: "1 sa 48 dk", "42 dk" (birim kısaltmaları <c>UiText</c> kaynağından).</summary>
internal static class DurationText
{
    public static string Human(IStringLocalizer<UiText> localizer, TimeSpan duration)
    {
        var totalMinutes = Math.Max(1, (int)Math.Round(duration.TotalMinutes, MidpointRounding.AwayFromZero));
        var hours = totalMinutes / 60;
        var minutes = totalMinutes % 60;
        return hours > 0
            ? localizer["Duration.HoursMinutes", hours, minutes]
            : localizer["Duration.Minutes", minutes];
    }
}
