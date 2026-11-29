namespace MediaManager.Web.Hosting;

/// <summary>
/// Merkezi hata yönetimi (CLAUDE.md §4): işlenmeyen istisnalar <c>/error</c> sayfasında, eşleşmeyen sayfa adresleri
/// <c>/error/{kod}</c> üzerinden yerelleştirilmiş sayfalarda gösterilir. Yığın izi kullanıcıya gösterilmez; istisna
/// ExceptionHandlerMiddleware tarafından korelasyon kimliğiyle loglanır.
/// </summary>
internal static class ErrorPages
{
    internal const string ErrorPath = "/error";
    internal const string StatusCodePathFormat = "/error/{0}";

    /// <summary>Sayfa olmayan yollar: API ve uçlar kendi durum kodlarını gövdesiz döndürür, HTML'e çevrilmez.</summary>
    private static readonly string[] NonPagePrefixes = ["/api", "/health", "/_framework", "/_content"];

    public static IApplicationBuilder UseMediaManagerExceptionHandler(this IApplicationBuilder app) =>
        app.UseExceptionHandler(ErrorPath, createScopeForErrors: true);

    /// <summary>Yalnızca tarayıcının sayfa istekleri için (GET/HEAD, <c>Accept: text/html</c>) durum kodu sayfası.</summary>
    public static IApplicationBuilder UseMediaManagerStatusCodePages(this IApplicationBuilder app) =>
        app.UseWhen(IsPageRequest, branch => branch.UseStatusCodePagesWithReExecute(StatusCodePathFormat));

    internal static bool IsPageRequest(HttpContext context)
    {
        var request = context.Request;
        return (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
            && request.Headers.Accept.Any(value => value?.Contains("text/html", StringComparison.OrdinalIgnoreCase) == true)
            && !NonPagePrefixes.Any(prefix => request.Path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase));
    }
}
