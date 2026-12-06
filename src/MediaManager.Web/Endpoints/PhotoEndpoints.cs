using System.Globalization;
using MediaManager.Application.Photos;
using MediaManager.Application.Playback;
using Microsoft.Net.Http.Headers;

namespace MediaManager.Web.Endpoints;

/// <summary>
/// Galeri görüntüleyicisi (İB 8.4): <c>GET /api/photos/{itemId}/view</c> ekran görseli (2048 px WebP, ilk istekte üretilir; GIF
/// özgün dosya) ve <c>GET /api/photos/{itemId}/info</c> bilgi paneli. Erişim filtresi öğeden gelir; görünmeyen öğe 404.
/// Özgün dosya <c>/api/stream/{fileId}</c> ile indirilir.
/// </summary>
internal static class PhotoEndpoints
{
    public static IEndpointRouteBuilder MapPhotoEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/photos/{itemId:guid}/view", ViewAsync);
        endpoints.MapGet("/api/photos/{itemId:guid}/info", InfoAsync);
        return endpoints;
    }

    internal static async Task<IResult> ViewAsync(Guid itemId, PhotoQueries photos, HttpContext context, CancellationToken cancellationToken)
    {
        var (status, image) = await photos.GetViewImageAsync(itemId, cancellationToken);
        if (status == StreamLookupStatus.SourceOffline)
        {
            return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Medya kaynağı çevrimdışı.");
        }

        if (image is null)
        {
            return Results.NotFound();
        }

        context.Response.Headers.CacheControl = "private, no-cache";
        return Results.File(image.FullPath, image.ContentType, lastModified: image.LastModifiedUtc,
            entityTag: new EntityTagHeaderValue($"\"{image.LastModifiedUtc.Ticks.ToString("x", CultureInfo.InvariantCulture)}\""));
    }

    /// <summary>Bilgi paneli: değerler kullanıcının diline göre biçimlendirilmiş metinlerdir (etiketler sayfadadır).</summary>
    internal static async Task<IResult> InfoAsync(Guid itemId, PhotoQueries photos, HttpContext context, CancellationToken cancellationToken)
    {
        if (await photos.GetDetailsAsync(itemId, cancellationToken) is not { } details)
        {
            return Results.NotFound();
        }

        var culture = CultureInfo.CurrentCulture;
        context.Response.Headers.CacheControl = "private, no-cache";
        return Results.Ok(new
        {
            details.Title,
            Taken = details.DateTaken?.ToString("f", culture),
            details.DateFromExif,
            Size = details.Width > 0 ? $"{details.Width} × {details.Height}" : null,
            Format = details.Format?.ToUpperInvariant(),
            File = FormatBytes(details.SizeBytes, culture),
            details.Camera,
            details.Lens,
            Exposure = string.Join(" · ", new[]
            {
                details.Aperture is { } f ? "ƒ/" + f.ToString("0.#", culture) : null,
                details.ExposureTime,
                details.FocalLengthMm is { } mm ? mm.ToString("0.#", culture) + " mm" : null,
                details.Iso is { } iso ? "ISO " + iso.ToString(culture) : null,
            }.OfType<string>()) is { Length: > 0 } exposure ? exposure : null,
            details.Album,
            Download = details.FileId is { } fileId ? $"api/stream/{fileId}" : null,
        });
    }

    private static string FormatBytes(long bytes, CultureInfo culture) => bytes switch
    {
        >= 1024 * 1024 => (bytes / 1024d / 1024d).ToString("0.0", culture) + " MB",
        >= 1024 => (bytes / 1024d).ToString("0", culture) + " KB",
        _ => bytes.ToString(culture) + " B",
    };
}
