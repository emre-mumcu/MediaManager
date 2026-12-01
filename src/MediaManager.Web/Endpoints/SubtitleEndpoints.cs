using MediaManager.Application.Playback;
using Microsoft.Net.Http.Headers;

namespace MediaManager.Web.Endpoints;

/// <summary>
/// Altyazılar WebVTT olarak (Architecture §6.7, İB 7.3): <c>GET /api/subs/{fileId}/embedded/{streamIndex}</c> ve
/// <c>GET /api/subs/{fileId}/external/{subtitleId}</c>. Erişim filtresi dosyanın öğesinden gelir (ADR-0015); görünmeyen dosya 404.
/// Görüntü tabanlı altyazı 422 (videoya gömülerek gösterilir, İB 7.5); çeviri başarısızsa 422. ETag kaynak sürümüdür.
/// </summary>
internal static class SubtitleEndpoints
{
    private const string ContentType = "text/vtt; charset=utf-8";

    public static IEndpointRouteBuilder MapSubtitleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/subs/{fileId:guid}/embedded/{streamIndex:int:min(0)}", EmbeddedAsync);
        endpoints.MapGet("/api/subs/{fileId:guid}/external/{subtitleId:guid}", ExternalAsync);
        return endpoints;
    }

    internal static async Task<IResult> EmbeddedAsync(Guid fileId, int streamIndex, SubtitleService subtitles, HttpContext context, CancellationToken cancellationToken) =>
        ToResult(await subtitles.GetEmbeddedAsync(fileId, streamIndex, cancellationToken), context);

    internal static async Task<IResult> ExternalAsync(Guid fileId, Guid subtitleId, SubtitleService subtitles, HttpContext context, CancellationToken cancellationToken) =>
        ToResult(await subtitles.GetExternalAsync(fileId, subtitleId, cancellationToken), context);

    private static IResult ToResult((SubtitleStatus Status, SubtitleFile? File) result, HttpContext context)
    {
        if (result is not { Status: SubtitleStatus.Found, File: { } file })
        {
            return result.Status == SubtitleStatus.NotFound ? Results.NotFound() : Results.UnprocessableEntity();
        }

        context.Response.Headers.CacheControl = "private, no-cache";
        return Results.File(file.Path, ContentType, lastModified: file.LastModifiedUtc, entityTag: new EntityTagHeaderValue($"\"{file.Version}\""));
    }
}
