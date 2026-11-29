using MediaManager.Web.Theming;
using Microsoft.AspNetCore.Mvc;

namespace MediaManager.Web.Endpoints;

/// <summary>
/// <c>POST /theme</c>: tema seçiciden gelen formu işler, <c>mm.theme</c> çerezini yazar ve sayfaya geri döner (ADR-0030).
/// Antiforgery doğrulaması form bağlaması nedeniyle otomatiktir.
/// </summary>
internal static class ThemeEndpoints
{
    internal const string Route = "/theme";

    public static IEndpointRouteBuilder MapThemeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Route, SetTheme).AllowAnonymous(); // giriş ve kurulum sayfalarında da kullanılır
        return endpoints;
    }

    internal static IResult SetTheme(
        [FromForm] string? theme,
        [FromForm] string? returnUrl,
        HttpContext httpContext,
        TimeProvider timeProvider)
    {
        if (!ThemePreference.TryParse(theme, out var mode))
        {
            return Results.BadRequest();
        }

        PreferenceCookies.Write(httpContext, timeProvider, ThemePreference.CookieName, ThemePreference.ToValue(mode));
        return PreferenceCookies.RedirectBack(returnUrl);
    }
}
