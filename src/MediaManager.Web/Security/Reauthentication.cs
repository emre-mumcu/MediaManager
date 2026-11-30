using MediaManager.Application.Accounts;
using MediaManager.Application.Users;
using MediaManager.Web.Endpoints;
using Microsoft.AspNetCore.Components;

namespace MediaManager.Web.Security;

/// <summary>
/// Hassas sayfalar için yeniden kimlik doğrulama kapısı (Architecture §5.4): parola, 2FA ayarları ve kullanıcı silme.
/// Kimlik doğrulama son 10 dakika içinde değilse kullanıcı <c>/account/reauth</c> sayfasına, işlem sonrası geri dönmek üzere
/// yönlendirilir. Sayfalar bunu <c>OnInitialized</c>'da çağırır; böylece hem görüntüleme hem form gönderimi korunur.
/// </summary>
internal static class Reauthentication
{
    public static bool IsRecent(HttpContext? context, TimeProvider timeProvider) =>
        RecentAuthentication.IsRecent(context?.User.FindFirst(AppClaimTypes.AuthenticatedAt)?.Value, timeProvider.GetUtcNow());

    /// <summary>Kimlik doğrulama yakın zamanda değilse yönlendirir ve <see langword="false"/> döner.</summary>
    public static bool Require(HttpContext? context, NavigationManager navigation, TimeProvider timeProvider)
    {
        if (IsRecent(context, timeProvider))
        {
            return true;
        }

        var returnUrl = "/" + navigation.ToBaseRelativePath(navigation.Uri);
        navigation.NavigateTo($"{AuthenticationSetup.ReauthenticatePath.TrimStart('/')}?ReturnUrl={Uri.EscapeDataString(returnUrl)}");
        return false;
    }

    /// <summary>Dönüş adresi yalnızca uygulama içi bir yol olabilir.</summary>
    public static string SafeReturnUrl(string? returnUrl) => PreferenceCookies.IsLocalPath(returnUrl) ? returnUrl! : "/";
}
