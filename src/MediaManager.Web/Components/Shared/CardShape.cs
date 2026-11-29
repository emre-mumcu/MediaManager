using MediaManager.Domain.Libraries;

namespace MediaManager.Web.Components.Shared;

/// <summary>Kart biçimi (ADR-0028 D3): film/dizi 2:3 poster, klip/kişisel video 16:9, fotoğraf kare.</summary>
public enum CardShape
{
    Poster,
    Thumb,
    Square,
}

/// <summary>Kart biçiminin tema sınıflarına ve kütüphane türüne eşlenmesi.</summary>
internal static class CardShapes
{
    /// <summary>Kart sınıfı: <c>.mm-poster</c>, <c>.mm-thumb</c>, <c>.mm-square</c>.</summary>
    public static string CardClass(CardShape shape) => shape switch
    {
        CardShape.Thumb => "mm-thumb",
        CardShape.Square => "mm-square",
        _ => "mm-poster",
    };

    /// <summary>Şerit ve ızgara düzen sınıfı: <c>posters</c>, <c>thumbs</c>, <c>squares</c>.</summary>
    public static string LayoutClass(CardShape shape) => shape switch
    {
        CardShape.Thumb => "thumbs",
        CardShape.Square => "squares",
        _ => "posters",
    };

    /// <summary>Kütüphane türüne göre kart biçimi (D3).</summary>
    public static CardShape For(LibraryKind kind) => kind switch
    {
        LibraryKind.Videos => CardShape.Thumb,
        LibraryKind.Photos => CardShape.Square,
        _ => CardShape.Poster,
    };
}
