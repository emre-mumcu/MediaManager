using MediaManager.Domain.Libraries;

namespace MediaManager.Web.Components.Layout;

/// <summary>Kütüphane türüne göre Bootstrap Icons sınıfı (ADR-0028, D9).</summary>
internal static class NavIcons
{
    public static string For(LibraryKind kind) => kind switch
    {
        LibraryKind.Movies => "bi-film",
        LibraryKind.TvShows => "bi-tv",
        LibraryKind.Videos => "bi-camera-video",
        LibraryKind.Photos => "bi-images",
        _ => "bi-collection-play",
    };
}
