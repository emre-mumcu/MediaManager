using MediaManager.Domain.Libraries;

namespace MediaManager.Web.Components.Shared;

/// <summary>Kütüphaneye göz atma adresi: fotoğraf kütüphanesi galeriye (İB 8.3), diğerleri kütüphane sayfasına gider.</summary>
internal static class LibraryLinks
{
    public static string Browse(Guid libraryId, LibraryKind kind) =>
        kind == LibraryKind.Photos ? $"photos/{libraryId}" : $"libraries/{libraryId}";
}
