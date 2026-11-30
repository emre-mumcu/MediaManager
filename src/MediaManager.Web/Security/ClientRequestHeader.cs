namespace MediaManager.Web.Security;

/// <summary>
/// Durum değiştiren JavaScript API'leri (<c>/api</c> altında POST/PUT/PATCH/DELETE) <c>X-MM-Request: 1</c> başlığını ister
/// (Architecture §5.2, Risks.md S10). Başka bir siteden gönderilen form veya basit istek bu özel başlığı ekleyemez; başlık
/// yoksa 403 döner. Blazor formları ise antiforgery token kullanır.
/// </summary>
internal static class ClientRequestHeader
{
    internal const string Name = "X-MM-Request";
    internal const string Value = "1";

    /// <summary>Uca filtreyi ve uç taraması testinin aradığı işareti ekler.</summary>
    public static RouteHandlerBuilder RequireClientHeader(this RouteHandlerBuilder builder) =>
        builder.AddEndpointFilter(Filter).WithMetadata(new Marker());

    private static ValueTask<object?> Filter(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        string.Equals(context.HttpContext.Request.Headers[Name], Value, StringComparison.Ordinal)
            ? next(context)
            : ValueTask.FromResult<object?>(Results.StatusCode(StatusCodes.Status403Forbidden));

    /// <summary>Uç metadata'sı: bu uç <c>X-MM-Request</c> başlığını ister.</summary>
    internal sealed class Marker;
}
