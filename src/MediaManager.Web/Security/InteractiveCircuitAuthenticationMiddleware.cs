namespace MediaManager.Web.Security;

/// <summary>
/// Interactive Server circuit'i (<c>/_blazor</c>; ADR-0023) yalnızca oturum açmış kullanıcıya açılır. Çerçeve bu ucu anonim
/// erişime açık eşler; uygulamada oturumsuz çalışan interaktif bileşen olmadığı için bağlantı baştan reddedilir.
/// </summary>
internal sealed class InteractiveCircuitAuthenticationMiddleware(RequestDelegate next)
{
    public const string CircuitPath = "/_blazor";

    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments(CircuitPath, StringComparison.OrdinalIgnoreCase)
            && context.User.Identity?.IsAuthenticated != true)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        return next(context);
    }
}
