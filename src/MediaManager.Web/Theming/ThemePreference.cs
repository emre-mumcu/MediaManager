namespace MediaManager.Web.Theming;

/// <summary>Kullanıcının tema tercihi (P0 §8 "Tema", ADR-0030).</summary>
internal enum ThemeMode
{
    /// <summary>Varsayılan sinematik koyu tema.</summary>
    Dark,

    /// <summary>Açık tema.</summary>
    Light,

    /// <summary>İşletim sisteminin tercihini izler (<c>prefers-color-scheme</c>).</summary>
    System,
}

/// <summary>
/// Tema tercihinin <c>mm.theme</c> çerezinden okunması ve sayfaya yansıtılması. Koyu ve açık tema sunucuda
/// <c>data-bs-theme</c> olarak çizilir. Sistem modunda sayfa koyu çizilir ve <c>wwwroot/js/theme-init.js</c>
/// (head içinde, eşzamanlı) ilk boyamadan önce işletim sistemi tercihini uygular; tema yanıp sönmez.
/// </summary>
internal static class ThemePreference
{
    public const string CookieName = "mm.theme";

    public static readonly IReadOnlyList<ThemeMode> Modes = [ThemeMode.Dark, ThemeMode.Light, ThemeMode.System];

    public static ThemeMode Default => ThemeMode.Dark;

    /// <summary>Çerezdeki tercih; yoksa veya geçersizse varsayılan koyu tema.</summary>
    public static ThemeMode Read(HttpContext? httpContext) =>
        TryParse(httpContext?.Request.Cookies[CookieName], out var mode) ? mode : Default;

    public static bool TryParse(string? value, out ThemeMode mode)
    {
        foreach (var candidate in Modes)
        {
            if (string.Equals(ToValue(candidate), value, StringComparison.OrdinalIgnoreCase))
            {
                mode = candidate;
                return true;
            }
        }

        mode = Default;
        return false;
    }

    /// <summary>Çerezde ve <c>data-mm-theme</c> özniteliğinde kullanılan değer.</summary>
    public static string ToValue(ThemeMode mode) => mode switch
    {
        ThemeMode.Light => "light",
        ThemeMode.System => "system",
        _ => "dark",
    };

    /// <summary>Sunucunun çizdiği Bootstrap renk modu; sistem modu istemcide çözülene kadar koyudur.</summary>
    public static string BootstrapTheme(ThemeMode mode) => mode == ThemeMode.Light ? "light" : "dark";

    /// <summary>Tema seçicideki Bootstrap Icons sınıfı.</summary>
    public static string Icon(ThemeMode mode) => mode switch
    {
        ThemeMode.Light => "bi-sun",
        ThemeMode.System => "bi-circle-half",
        _ => "bi-moon-stars",
    };

    /// <summary><c>UiText</c> kaynağındaki adın anahtarı.</summary>
    public static string LabelKey(ThemeMode mode) => mode switch
    {
        ThemeMode.Light => "ThemePicker.Light",
        ThemeMode.System => "ThemePicker.System",
        _ => "ThemePicker.Dark",
    };
}
