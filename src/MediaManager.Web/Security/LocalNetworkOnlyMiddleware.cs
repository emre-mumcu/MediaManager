namespace MediaManager.Web.Security;

/// <summary>
/// Yerel ağ dışından gelen istekleri 403 ile reddeder (ADR-0005). Modemde yanlışlıkla açılan bir
/// port yönlendirmesine karşı ikinci savunma hattıdır. <c>X-Forwarded-For</c> dikkate alınmaz (reverse proxy yok).
/// </summary>
internal sealed class LocalNetworkOnlyMiddleware(
    RequestDelegate next,
    LocalNetworkPolicy policy,
    ILogger<LocalNetworkOnlyMiddleware> logger)
{
    public Task InvokeAsync(HttpContext context)
    {
        var remoteAddress = context.Connection.RemoteIpAddress;
        if (policy.IsAllowed(remoteAddress))
        {
            return next(context);
        }

        logger.LogWarning("Yerel ağ dışından gelen istek reddedildi: {RemoteAddress}", remoteAddress?.ToString() ?? "(bilinmiyor)");
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }
}
