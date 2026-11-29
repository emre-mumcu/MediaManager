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

    public static IEndpointRouteBuilder MapCultureEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Route, SetCulture).AllowAnonymous(); // giriş ve kurulum sayfalarında da kullanılır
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

        PreferenceCookies.Write(
            httpContext,
            timeProvider,
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(selected)));

        return PreferenceCookies.RedirectBack(returnUrl);
    }
}
