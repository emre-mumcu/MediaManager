using MediaManager.Application.Media;

namespace MediaManager.Web.Components.Shared;

/// <summary>
/// Uygulama içi görsel adresleri (<c>/api/img/{id}/{tür}?v=</c>). Sürüm parametresi önbelleği görsel değişince
/// geçersiz kılar; görsel yoksa <see langword="null"/> döner ve bileşen ikonlu zemin gösterir.
/// </summary>
internal static class MediaImages
{
    public static string? Poster(Guid itemId, int? version) => Url(itemId, "poster", version);

    public static string? Thumb(Guid itemId, int? version) => Url(itemId, "thumb", version);

    public static string? Backdrop(Guid itemId, int? version) => Url(itemId, "backdrop", version);

    /// <summary>
    /// Kart biçimine uygun görsel: yatay ve kare (galeri) kartta thumb, diğerlerinde poster.
    /// </summary>
    public static string? ForCard(MediaCard item, CardShape shape) => shape is CardShape.Thumb or CardShape.Square
        ? Thumb(item.Id, item.ThumbVersion)
        : Poster(item.Id, item.PosterVersion);

    /// <summary>Kartın bağlantısı: dizi kendi sayfasına, fotoğraf ekran görseline, diğerleri içerik sayfasına gider.</summary>
    public static string Link(MediaCard item) => item.Kind switch
    {
        Domain.Media.MediaItemKind.Series => $"series/{item.Id}",
        Domain.Media.MediaItemKind.Photo => $"api/photos/{item.Id}/view",
        _ => $"items/{item.Id}",
    };

    private static string? Url(Guid itemId, string type, int? version) =>
        version is { } value ? $"api/img/{itemId}/{type}?v={value}" : null;
}
