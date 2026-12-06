using MediaManager.Domain.Photos;

namespace MediaManager.Application.Abstractions;

/// <summary>Üretilen fotoğraf görseli: cache dizinine göreli yol ve boyutlar.</summary>
public sealed record RenderedPhoto(string CachePath, int Width, int Height);

/// <summary>
/// Fotoğraf okuma ve önizleme üretimi (ADR-0020): EXIF MetadataExtractor ile, görüntü SkiaSharp ile. Kaynak dosya yalnızca okunur;
/// çıktılar cache dizinine yazılır. Büyük görseller küçültülerek çözülür (bellek sınırı, Risks P8).
/// </summary>
public interface IPhotoImaging
{
    /// <summary>EXIF ve görüntü boyutları. Dosya görsel olarak çözülemezse <see langword="null"/>.</summary>
    PhotoInfo? Read(string fullPath, DateTime fileModifiedLocal);

    /// <summary>Izgara görseli (kısa kenar en fazla 400 px, yönü düzeltilmiş WebP). Çözülemezse <see langword="null"/>.</summary>
    RenderedPhoto? RenderGrid(string fullPath, Guid mediaItemId, CancellationToken cancellationToken);

    /// <summary>
    /// Görüntüleyici görseli (uzun kenar en fazla 2048 px): önbellekte varsa ve kaynaktan yeniyse oradan, yoksa ilk istekte üretilir
    /// (ADR-0020 güncellemesi). Tam yol; çözülemezse <see langword="null"/>.
    /// </summary>
    string? GetOrRenderView(string fullPath, Guid mediaItemId, DateTime sourceModifiedUtc, CancellationToken cancellationToken);
}
