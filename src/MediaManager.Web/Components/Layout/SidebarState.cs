namespace MediaManager.Web.Components.Layout;

/// <summary>
/// Masaüstü menüsünün daraltılmış durumu. Tarayıcıda <c>wwwroot/js/shell.js</c> çereze yazar; sunucu ilk çizimde
/// aynı durumu verir, böylece sayfa açılırken menü zıplamaz. Çerez adı ve değeri bileşen üzerinden betiğe
/// <c>data-*</c> öznitelikleriyle aktarılır (tek kaynak).
/// </summary>
internal static class SidebarState
{
    public const string CookieName = "mm.sidebar";
    public const string CollapsedValue = "collapsed";

    public static bool IsCollapsed(HttpContext? httpContext) =>
        httpContext is not null
        && string.Equals(httpContext.Request.Cookies[CookieName], CollapsedValue, StringComparison.Ordinal);
}
