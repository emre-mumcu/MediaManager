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
    /// Verilen zamandan başlayan kısa bir pencerede en temsilci kareyi çıkarır ve parlaklığını ölçer.
    /// Kare çıkarılamazsa <c>null</c> döner.
    /// </summary>
    Task<IVideoFrame?> CaptureAsync(string videoPath, int videoStreamIndex, TimeSpan time, CancellationToken cancellationToken);
}

/// <summary>Üretilen bir görsel dosyası.</summary>
/// <param name="Type">Görsel türü.</param>
/// <param name="CachePath">Cache dizinine göreli yol.</param>
/// <param name="Width">Genişlik.</param>
/// <param name="Height">Yükseklik.</param>
public sealed record RenderedArtwork(ArtworkType Type, string CachePath, int Width, int Height);

/// <summary>Bir kareden poster, backdrop ve thumb üretir ve cache dizinine yazar.</summary>
public interface IArtworkRenderer
{
    Task<IReadOnlyList<RenderedArtwork>> RenderFromFrameAsync(IVideoFrame frame, Guid mediaItemId, CancellationToken cancellationToken);
}
