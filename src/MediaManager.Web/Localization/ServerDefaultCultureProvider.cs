using MediaManager.Application.Setup;
using Microsoft.AspNetCore.Localization;

namespace MediaManager.Web.Localization;

/// <summary>
/// Kullanıcı dil seçmediyse sunucunun varsayılan dili (ilk kurulumda seçilir, İB 5.2). Kurulumdan önce veya ayar
/// yoksa sonuç vermez ve <see cref="AppCultures.Default"/> kullanılır. Değer süreç içinde önbelleklenir.
/// </summary>
internal sealed class ServerDefaultCultureProvider : RequestCultureProvider
{
    public override async Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
    {
        var setup = httpContext.RequestServices.GetRequiredService<SetupService>();
        var culture = AppCultures.Find(await setup.GetDefaultCultureAsync(httpContext.RequestAborted));
        return culture is null ? null : new ProviderCultureResult(culture.Name);
    }
}
