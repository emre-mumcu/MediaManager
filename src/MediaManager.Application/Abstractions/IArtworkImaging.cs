using MediaManager.Application.Artworks;
using MediaManager.Domain.Artworks;

namespace MediaManager.Application.Abstractions;

/// <summary>Geçici dosyada tutulan bir video karesi. Atıldığında geçici dosya silinir.</summary>
public interface IVideoFrame : IDisposable
{
    TimeSpan Time { get; }

    FrameStatistics Statistics { get; }
}

/// <summary>Videodan kare çıkarma (FFmpeg).</summary>
public interface IVideoFrameSource
{
    /// <summary>
    /// Verilen zamandan başlayan kısa bir pencerede en temsilci kareyi çıkarır ve parlaklığını ölçer. <paramref name="hdr"/>
    /// <see cref="Domain.Media.HdrFormat.None"/> değilse HDR kare SDR'ye çevrilir (Architecture §6.5); FFmpeg'de gerekli süzgeç yoksa düz kare alınır. Kare çıkarılamazsa
    /// <c>null</c> döner.
    /// </summary>
    Task<IVideoFrame?> CaptureAsync(string videoPath, int videoStreamIndex, TimeSpan time, Domain.Media.HdrFormat hdr, CancellationToken cancellationToken);

    /// <summary>Videoya gömülü kapak görselini (<c>attached_pic</c> akışı) çıkarır; çıkarılamazsa <c>null</c>.</summary>
    Task<IVideoFrame?> ExtractAttachedPictureAsync(string videoPath, int streamIndex, CancellationToken cancellationToken);
}

/// <summary>Üretilen bir görsel dosyası.</summary>
/// <param name="Type">Görsel türü.</param>
/// <param name="CachePath">Cache dizinine göreli yol.</param>
/// <param name="Width">Genişlik.</param>
/// <param name="Height">Yükseklik.</param>
public sealed record RenderedArtwork(ArtworkType Type, string CachePath, int Width, int Height);

/// <summary>Bir kareden veya yerel görselden poster, backdrop ve thumb üretimi (SkiaSharp).</summary>
public interface IArtworkRenderer
{
    /// <summary>Kareden istenen türleri üretir.</summary>
    Task<IReadOnlyList<RenderedArtwork>> RenderAsync(IVideoFrame frame, Guid mediaItemId, IReadOnlyCollection<ArtworkType> types, CancellationToken cancellationToken);

    /// <summary>
    /// Medya klasöründeki yerel görselden (salt okunur) istenen türleri üretir. Dosya okunamazsa, görsel değilse veya boyut
    /// sınırlarını aşıyorsa <c>null</c> döner.
    /// </summary>
    Task<IReadOnlyList<RenderedArtwork>?> RenderFromFileAsync(string imagePath, Guid mediaItemId, IReadOnlyCollection<ArtworkType> types, CancellationToken cancellationToken);

    /// <summary>Elle kare seçiminin önizlemesi: en fazla <paramref name="maxWidth"/> piksel genişlikte WebP (önbelleğe alınmaz).</summary>
    Task<byte[]> RenderPreviewAsync(IVideoFrame frame, int maxWidth, CancellationToken cancellationToken);

    /// <summary>
    /// Kullanıcının yüklediği görseli doğrular ve yeniden kodlar (Risks.md S12): görsel olarak çözülemeyen, boyut veya piksel sınırını
    /// aşan dosya reddedilir; EXIF ve gömülü veri atılır. Sonuç yükleme dizininde (<see cref="AppPaths.Uploads"/>) öğe ve türe
    /// göre adlandırılır. Reddedilirse <see langword="null"/>, kabul edilirse yeniden kodlanmış dosyanın tam yolu.
    /// </summary>
    Task<string?> SaveUploadAsync(string sourcePath, Guid mediaItemId, ArtworkType type, CancellationToken cancellationToken);
}
