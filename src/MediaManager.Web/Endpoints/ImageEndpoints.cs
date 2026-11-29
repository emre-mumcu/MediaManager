using MediaManager.Application.Artworks;
using MediaManager.Domain.Artworks;
using Microsoft.Net.Http.Headers;

namespace MediaManager.Web.Endpoints;

/// <summary>
/// Görsel sunumu (Architecture §6.5): <c>GET /api/img/{itemId}/{poster|backdrop|thumb}?v={sürüm}</c>.
/// ETag = görsel sürümü (If-None-Match → 304). URL'deki sürüm güncelse yanıt bir yıl değişmez olarak önbelleklenir.
/// Erişim kontrolü Phase 5'te (İB 5.4) eklenecek; Phase 2–4'te uygulama yalnızca bu bilgisayardan erişilebilir.
/// </summary>
internal static class ImageEndpoints
{
    internal const string ImmutableCacheControl = "private, max-age=31536000, immutable";
    internal const string RevalidateCacheControl = "private, no-cache";

    public static IEndpointRouteBuilder MapImageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/img/{itemId:guid}/{type}", GetAsync);
        return endpoints;
    }

    internal static async Task<IResult> GetAsync(
        Guid itemId,
        string type,
        int? v,
        ArtworkQueries queries,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!TryParseType(type, out var artworkType))
        {
            return Results.NotFound();
        }

        var file = await queries.FindAsync(itemId, artworkType, cancellationToken);
        if (file is null)
        {
            return Results.NotFound();
        }

        context.Response.Headers.CacheControl = v == file.Version ? ImmutableCacheControl : RevalidateCacheControl;
        return Results.File(
            file.FullPath,
            "image/webp",
            lastModified: file.LastModifiedUtc,
            entityTag: new EntityTagHeaderValue($"\"{file.Version}\""));
    }

    internal static bool TryParseType(string value, out ArtworkType type)
    {
        type = value switch
        {
            _ when value.Equals("poster", StringComparison.OrdinalIgnoreCase) => ArtworkType.Poster,
            _ when value.Equals("backdrop", StringComparison.OrdinalIgnoreCase) => ArtworkType.Backdrop,
            _ when value.Equals("thumb", StringComparison.OrdinalIgnoreCase) => ArtworkType.Thumb,
            _ => 0,
        };
        return type != 0;
    }
}
