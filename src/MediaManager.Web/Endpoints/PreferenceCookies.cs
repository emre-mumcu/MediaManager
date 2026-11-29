using System.Diagnostics.CodeAnalysis;

namespace MediaManager.Web.Endpoints;

/// <summary>
/// Arayüz tercihlerini (dil, tema) saklayan çerezler ve formdan gelen dönüş adresinin denetimi.
/// Kullanıcı hesapları gelince (İB 5.3) tercih hesaba da yazılır; çerez oturum açmamış istemci için kalır.
/// </summary>
internal static class PreferenceCookies
{
    /// <summary>Tercihler bir yıl hatırlanır.</summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(365);

    /// <summary>Çerezi yazar: yalnızca sunucu okur (HttpOnly), SameSite=Lax, HTTPS'te Secure.</summary>
    public static void Write(HttpContext httpContext, TimeProvider timeProvider, string name, string value) =>
        httpContext.Response.Cookies.Append(name, value, new CookieOptions
        {
            Path = "/",
            Expires = timeProvider.GetUtcNow().Add(Lifetime),
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Secure = httpContext.Request.IsHttps,
        });

    /// <summary>Dönüş adresi uygulama içi bir yol ise onu, değilse ana sayfayı döndürür (açık yönlendirme yok).</summary>
    public static IResult RedirectBack(string? returnUrl) =>
        Results.LocalRedirect(IsLocalPath(returnUrl) ? returnUrl : "/");

    /// <summary><c>/</c> ile başlayan, <c>//</c> veya <c>/\</c> ile başlamayan ve kontrol karakteri içermeyen yol.</summary>
    internal static bool IsLocalPath([NotNullWhen(true)] string? url) =>
        !string.IsNullOrEmpty(url)
        && url[0] == '/'
        && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'))
        && !url.Any(char.IsControl);
}
