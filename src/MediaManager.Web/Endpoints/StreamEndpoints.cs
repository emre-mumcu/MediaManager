using MediaManager.Application.Playback;
using Microsoft.Net.Http.Headers;

namespace MediaManager.Web.Endpoints;

/// <summary>
/// Direct Play akışı (Architecture §6.7): <c>GET /api/stream/{fileId}</c>, HTTP Range destekli (ileri-geri sarma).
/// Dosya Kestrel tarafından parça parça okunur; belleğe alınmaz. Erişim kontrolü İB 5.4'te eklenecek.
/// </summary>
internal static class StreamEndpoints
{
    public static IEndpointRouteBuilder MapStreamEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/stream/{fileId:guid}", GetAsync);
        return endpoints;
    }

    internal static async Task<IResult> GetAsync(Guid fileId, StreamableFiles files, HttpContext context, CancellationToken cancellationToken)
    {
        var (status, file) = await files.ResolveAsync(fileId, cancellationToken);
        switch (status)
        {
            case StreamLookupStatus.SourceOffline:
                return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Medya kaynağı çevrimdışı.");
            case StreamLookupStatus.NotFound:
                return Results.NotFound();
        }

        context.Response.Headers.CacheControl = "private, no-cache";
        return Results.File(
            file!.FullPath,
            file.ContentType,
            lastModified: file.LastModifiedUtc,
            entityTag: new EntityTagHeaderValue($"\"{file.Length:x}-{file.LastModifiedUtc.Ticks:x}\""),
            enableRangeProcessing: true);
    }
}
