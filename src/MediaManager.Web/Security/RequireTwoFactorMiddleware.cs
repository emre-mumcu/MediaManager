using MediaManager.Application.Security;
using MediaManager.Application.Users;

namespace MediaManager.Web.Security;

/// <summary>
/// "Yöneticiler için 2FA zorunlu" ayarı açıksa (Architecture §5.3; varsayılan kapalı), 2FA'sı olmayan SuperAdmin ve Admin
/// 2FA kurulum sayfasına yönlendirilir; API istekleri 403 alır. Kurulum için gereken sayfalar (2FA, yeniden kimlik
/// doğrulama, parola), çıkış, statik dosyalar, hata sayfaları ve dil/tema tercihi açıktır. Zorunlu parola değişikliği
/// önce gelir (<see cref="MustChangePasswordMiddleware"/>).
/// </summary>
internal sealed class RequireTwoFactorMiddleware(RequestDelegate next)
{
    private static readonly string[] AllowedPrefixes =
    [
        AuthenticationSetup.TwoFactorPath, AuthenticationSetup.ReauthenticatePath, AuthenticationSetup.PasswordPath, AuthenticationSetup.LogoutPath,
        "/_framework", "/_content", "/css", "/js", "/lib", "/error", "/not-found", "/culture", "/theme",
    ];

    public async Task InvokeAsync(HttpContext context, SecuritySettings settings)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated == true
            && (user.IsInRole(AppRoles.SuperAdmin) || user.IsInRole(AppRoles.Admin))
            && !user.HasClaim(claim => claim.Type == AppClaimTypes.TwoFactorEnabled)
            && !AllowedPrefixes.Any(prefix => context.Request.Path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
            && await settings.RequireAdminTwoFactorAsync(context.RequestAborted))
        {
            if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
            }
            else
            {
                context.Response.Redirect(AuthenticationSetup.TwoFactorPath);
            }

            return;
        }

        await next(context);
    }
}
