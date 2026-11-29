using MediaManager.Application.Playback;

namespace MediaManager.Web.Endpoints;

/// <summary>Oynatıcının bildirdiği konum.</summary>
/// <param name="FileId">Oynatılan dosya.</param>
/// <param name="PositionSeconds">Konum (saniye).</param>
internal sealed record ProgressReport(Guid FileId, double PositionSeconds);

/// <summary>
/// <c>POST /api/progress</c> (Architecture §6.7). Durum değiştiren JS API'si olduğu için <c>X-MM-Request: 1</c>
/// başlığı zorunludur (Risks.md S10); başka bir siteden gönderilen form bu başlığı ekleyemez.
/// </summary>
internal static class ProgressEndpoints
{
    internal const string RequestHeaderName = "X-MM-Request";

    /// <summary>Makul olmayan konumlar (7 günden uzun) reddedilir; süreyi aşan konum domain'de tamamlanma sayılır.</summary>
    internal const double MaximumPositionSeconds = 7 * 24 * 3600;

    public static IEndpointRouteBuilder MapProgressEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/progress", PostAsync).AddEndpointFilter(RequireClientHeader);
        return endpoints;
    }

    internal static async Task<IResult> PostAsync(ProgressReport report, PlaybackProgressService progress, CancellationToken cancellationToken)
    {
        if (double.IsNaN(report.PositionSeconds) || report.PositionSeconds is < 0 or > MaximumPositionSeconds)
        {
            return Results.BadRequest();
        }

        var outcome = await progress.ReportAsync(report.FileId, TimeSpan.FromSeconds(report.PositionSeconds), cancellationToken);
        return outcome is null ? Results.NotFound() : Results.NoContent();
    }

    private static ValueTask<object?> RequireClientHeader(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        string.Equals(context.HttpContext.Request.Headers[RequestHeaderName], "1", StringComparison.Ordinal)
            ? next(context)
            : ValueTask.FromResult<object?>(Results.StatusCode(StatusCodes.Status403Forbidden));
}
