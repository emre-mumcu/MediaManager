using System.Globalization;

namespace MediaManager.Web.Localization;

/// <summary>
/// Boyut, süre ve tarihlerin kullanıcının diline göre biçimlendirilmesi (P0 §8). Kültür verilmezse
/// isteğin kültürü (<see cref="CultureInfo.CurrentCulture"/>) kullanılır.
/// </summary>
internal static class DisplayFormat
{
    /// <summary>Değer yokken gösterilen işaret (dile bağlı değildir).</summary>
    public const string Missing = "—";

    private const long Kibibyte = 1L << 10;
    private const long Mebibyte = 1L << 20;
    private const long Gibibyte = 1L << 30;

    /// <summary>Dosya boyutu: "1,5 GB" (tr, de) / "1.5 GB" (en). Birim kısaltmaları bütün dillerde aynıdır.</summary>
    public static string Size(long bytes, CultureInfo? culture = null)
    {
        var provider = culture ?? CultureInfo.CurrentCulture;
        return bytes switch
        {
            >= Gibibyte => (bytes / (double)Gibibyte).ToString("0.0", provider) + " GB",
            >= Mebibyte => (bytes / (double)Mebibyte).ToString("0.0", provider) + " MB",
            _ => (bytes / (double)Kibibyte).ToString("0", provider) + " KB",
        };
    }

    /// <summary>Oynatma süresi: "1:02:03" veya "4:05". Saat biçimi bütün desteklenen dillerde aynıdır.</summary>
    public static string Duration(TimeSpan? duration) => duration is { } value
        ? value.ToString(value.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture)
        : Missing;

    /// <summary>UTC zamanı sunucunun saat diliminde, kültürün kısa tarih + saat biçimiyle gösterir.</summary>
    public static string Date(DateTime? utc, CultureInfo? culture = null, TimeZoneInfo? timeZone = null) => utc is { } value
        ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(value, DateTimeKind.Utc), timeZone ?? TimeZoneInfo.Local)
            .ToString("g", culture ?? CultureInfo.CurrentCulture)
        : Missing;
}
