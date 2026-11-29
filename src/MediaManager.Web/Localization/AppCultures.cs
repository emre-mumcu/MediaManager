using System.Globalization;

namespace MediaManager.Web.Localization;

/// <summary>
/// Arayüzün desteklediği kültürler (P0 §8 "Çoklu dil", ADR-0029). İlk eleman varsayılandır.
/// Yeni bir dil, kaynak dosyalarının (<c>Resources/*.{dil}.resx</c>) eklenmesi ve bu listeye kaydıyla gelir.
/// </summary>
internal static class AppCultures
{
    /// <summary>Türkçe (varsayılan), İngilizce, Almanca.</summary>
    public static readonly IReadOnlyList<CultureInfo> Supported =
    [
        CultureInfo.GetCultureInfo("tr-TR"),
        CultureInfo.GetCultureInfo("en-US"),
        CultureInfo.GetCultureInfo("de-DE"),
    ];

    /// <summary>Kullanıcı bir dil seçmediyse kullanılan kültür.</summary>
    public static CultureInfo Default => Supported[0];

    /// <summary>Ada göre (ör. <c>en-US</c>) desteklenen kültürü bulur; desteklenmiyorsa <see langword="null"/>.</summary>
    public static CultureInfo? Find(string? name) =>
        string.IsNullOrWhiteSpace(name)
            ? null
            : Supported.FirstOrDefault(culture => string.Equals(culture.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Dilin kendi dilindeki adı ("Türkçe", "English", "Deutsch"); çevrilmez, dil seçicide kullanılır.</summary>
    public static string NativeName(CultureInfo culture) => culture.Parent.NativeName;
}
