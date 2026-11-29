using MediaManager.Web.Localization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

namespace MediaManager.Web.Endpoints;

/// <summary>
/// <c>POST /culture</c>: dil seçiciden gelen formu işler, kültür çerezini yazar ve sayfaya geri döner (ADR-0029).
/// Form bağlaması yapan uç olduğu için antiforgery doğrulaması otomatik uygulanır; dönüş adresi yalnızca
/// uygulama içi bir yol olabilir (açık yönlendirme yok).
/// </summary>
internal static class CultureEndpoints
{
    internal const string Route = "/culture";

    /// <summary>Seçilen dil bir yıl hatırlanır.</summary>
    private static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(365);

    public static IEndpointRouteBuilder MapCultureEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Route, SetCulture);
        return endpoints;
    }

    internal static IResult SetCulture(
        [FromForm] string? culture,
        [FromForm] string? returnUrl,
        HttpContext httpContext,
        TimeProvider timeProvider)
    {
        var selected = AppCultures.Find(culture);
        if (selected is null)
        {
            return Results.BadRequest();
        }

        httpContext.Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(selected)),
            new CookieOptions
            {
                Path = "/",
                Expires = timeProvider.GetUtcNow().Add(CookieLifetime),
                HttpOnly = true,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                Secure = httpContext.Request.IsHttps,
            });

        return Results.LocalRedirect(IsLocalPath(returnUrl) ? returnUrl : "/");
    }

    /// <summary><c>/</c> ile başlayan, <c>//</c> veya <c>/\</c> ile başlamayan ve kontrol karakteri içermeyen yol.</summary>
    internal static bool IsLocalPath([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? url) =>
        !string.IsNullOrEmpty(url)
        && url[0] == '/'
        && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'))
        && !url.Any(char.IsControl);
}
