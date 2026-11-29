using System.Globalization;
using Serilog.Context;

namespace MediaManager.Web.Logging;

/// <summary>
/// Her isteğe bir korelasyon kimliği atar, yanıt başlığına yazar ve istek boyunca loglara ekler.
/// İstemcinin gönderdiği kimlik, log enjeksiyonunu önlemek için yalnızca güvenli biçimdeyse kabul edilir.
/// </summary>
internal sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    internal const string HeaderName = "X-Correlation-ID";
    internal const string LogPropertyName = "CorrelationId";
    internal const int MaxLength = 64;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = AcceptOrNull(context.Request.Headers[HeaderName])
            ?? Guid.CreateVersion7().ToString("N", CultureInfo.InvariantCulture);

        context.TraceIdentifier = correlationId;
        context.Response.Headers[HeaderName] = correlationId;

        // Yanıt başlamadan hemen önce yeniden yazılır: hata sayfası (UseExceptionHandler) yanıt başlıklarını temizlese de
        // kullanıcının gördüğü hata kimliği başlıkta da bulunur.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty(LogPropertyName, correlationId))
        {
            await next(context);
        }
    }

    /// <summary>Yalnızca 1–64 karakterlik, ASCII harf, rakam ve tire içeren değerleri kabul eder.</summary>
    internal static string? AcceptOrNull(string? candidate) =>
        candidate is { Length: > 0 and <= MaxLength }
        && candidate.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            ? candidate
            : null;
}
