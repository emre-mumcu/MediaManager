using MediaManager.Application.Users;

namespace MediaManager.Web.Security;

/// <summary>
/// Geçici parola (yönetici sıfırlaması, <c>reset-admin</c>) ile giriş yapan kullanıcı, parolasını değiştirene kadar başka
/// sayfaya geçemez (Architecture §5.7, Database-Design §3.1). Sayfa istekleri parola değiştirme sayfasına yönlenir, API
/// istekleri 403 alır. Çıkış, statik dosyalar, hata sayfaları ve dil/tema tercihi açıktır.
/// </summary>
internal sealed class MustChangePasswordMiddleware(RequestDelegate next)
{
    private static readonly string[] AllowedPrefixes =
    [
        AuthenticationSetup.PasswordPath, AuthenticationSetup.LogoutPath,
        "/_framework", "/_content", "/css", "/js", "/lib", "/error", "/not-found", "/culture", "/theme",
    ];

    public Task InvokeAsync(HttpContext context)
    {
        if (context.User.HasClaim(claim => claim.Type == AppClaimTypes.MustChangePassword)
            && !AllowedPrefixes.Any(prefix => context.Request.Path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
            }
            else
            {
                context.Response.Redirect(AuthenticationSetup.PasswordPath);
            }

            return Task.CompletedTask;
        }

        return next(context);
    }
}
