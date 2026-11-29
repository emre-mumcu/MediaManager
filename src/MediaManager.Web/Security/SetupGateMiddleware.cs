using MediaManager.Application.Setup;

namespace MediaManager.Web.Security;

/// <summary>
/// İlk kurulum kapısı (Architecture §5.6, P0 §5):
/// <list type="bullet">
/// <item>Kurulum tamamlanmadıysa her sayfa isteği <c>/setup</c>'a yönlendirilir; API istekleri 503 alır.</item>
/// <item><c>/setup</c> yalnızca sunucu bilgisayarından (loopback) kullanılabilir; bunu sayfa kendisi denetler.</item>
/// <item>Kurulum tamamlandıktan sonra <c>/setup</c> kalıcı olarak 404 döner.</item>
/// </list>
/// Statik dosyalar, hata sayfaları ve dil/tema tercihleri kurulum öncesinde de açıktır (kurulum sayfasının çalışması için).
/// </summary>
internal sealed class SetupGateMiddleware(RequestDelegate next)
{
    internal const string SetupPath = "/setup";

    private static readonly string[] AlwaysAllowedPrefixes =
        ["/_framework", "/_content", "/css", "/js", "/lib", "/error", "/not-found", "/culture", "/theme", "/health"];

    public async Task InvokeAsync(HttpContext context, SetupService setup)
    {
        var path = context.Request.Path;
        var isSetupPage = path.StartsWithSegments(SetupPath, StringComparison.OrdinalIgnoreCase);

        if (await setup.IsCompletedAsync(context.RequestAborted))
        {
            if (isSetupPage)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            await next(context);
            return;
        }

        if (isSetupPage || AlwaysAllowedPrefixes.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            await next(context);
            return;
        }

        if (path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        context.Response.Redirect(SetupPath);
    }
}
