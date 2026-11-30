namespace MediaManager.Web.Security;

/// <summary>
/// Güvenlik başlıkları (CLAUDE.md §2A, Risks.md S5 ve S9; İB 5.8). Her yanıta (sayfa, API, statik dosya, hata) eklenir.
/// <list type="bullet">
/// <item>CSP yalnızca <c>self</c> kaynaklara izin verir: harici betik, stil, font, görsel veya bağlantı yoktur; satır içi betik ve
/// <c>style</c> özniteliği de yoktur. İstisnalar: Bootstrap'in CSS içindeki <c>data:</c> SVG simgeleri (<c>img-src data:</c>) ve
/// video oynatıcının Media Source Extensions için kullandığı <c>blob:</c> adresleri (<c>media-src</c>, <c>worker-src</c>).</item>
/// <item>Sayfa başka bir sitede çerçeve içinde açılamaz (<c>frame-ancestors 'none'</c>, <c>X-Frame-Options: DENY</c>).</item>
/// <item>HSTS gönderilmez: yerel kök sertifikaya henüz güvenmemiş bir cihaz uyarıyı geçemez hale gelirdi.</item>
/// </list>
/// </summary>
internal sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    internal const string ContentSecurityPolicy =
        "default-src 'self'; " +
        "script-src 'self'; " +
        "style-src 'self'; " +
        "img-src 'self' data:; " +
        "font-src 'self'; " +
        "media-src 'self' blob:; " +
        "worker-src 'self' blob:; " +
        "connect-src 'self'; " +
        "object-src 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self'; " +
        "frame-ancestors 'none'";

    internal const string PermissionsPolicy = "camera=(), microphone=(), geolocation=(), payment=(), usb=(), interest-cohort=()";

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = PermissionsPolicy;
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Cross-Origin-Resource-Policy"] = "same-origin";
            return Task.CompletedTask;
        });

        return next(context);
    }
}
