using System.Security.Claims;
using MediaManager.Application.Accounts;
using MediaManager.Application.Users;
using MediaManager.Web.Security;
using Microsoft.AspNetCore.Antiforgery;

namespace MediaManager.Web.Endpoints;

/// <summary>
/// <c>POST /account/logout</c>: oturumu kapatır ve giriş sayfasına döner (İB 5.3). Kullanıcı menüsündeki formdan gelir;
/// antiforgery doğrulaması zorunludur, GET ile çıkış yapılamaz (CSRF).
/// </summary>
internal static class AccountEndpoints
{
    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(AuthenticationSetup.LogoutPath, LogoutAsync);
        return endpoints;
    }

    internal static async Task<IResult> LogoutAsync(
        HttpContext httpContext,
        IAntiforgery antiforgery,
        LoginService login,
        CancellationToken cancellationToken)
    {
        // Uç form bağlamadığı için Minimal API antiforgery doğrulamasını kendiliğinden uygulamaz; açıkça doğrulanır.
        if (!await antiforgery.IsRequestValidAsync(httpContext))
        {
            return Results.BadRequest();
        }

        if (Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            Guid? sessionId = Guid.TryParse(httpContext.User.FindFirstValue(AppClaimTypes.SessionId), out var parsed) ? parsed : null;
            await login.LogoutAsync(userId, sessionId, httpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken);
        }

        return Results.LocalRedirect(AuthenticationSetup.LoginPath);
    }
}
