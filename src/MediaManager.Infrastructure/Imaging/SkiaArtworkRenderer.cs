using System.Globalization;
using MediaManager.Application.Abstractions;
using MediaManager.Domain.Artworks;
using MediaManager.Infrastructure.FFmpeg;
using SkiaSharp;

namespace MediaManager.Infrastructure.Imaging;

/// <summary>
/// Bir kareden backdrop (en fazla 1920 px), poster (2:3 merkez kırpma, en fazla 600 px) ve thumb (en fazla 400 px)
/// üretir (Architecture §6.5, ADR-0020). Kaynaktan büyük görsel üretilmez. Dosyalar önce geçici adla yazılıp
/// sonra yerine taşınır; böylece okuyan bir istek yarım dosya görmez.
/// </summary>
internal sealed class SkiaArtworkRenderer(AppPaths paths) : IArtworkRenderer
{
    internal const int BackdropMaxWidth = 1920;
    internal const int PosterMaxWidth = 600;
    internal const int ThumbMaxWidth = 400;
    internal const int WebpQuality = 82;

    private static readonly SKSamplingOptions Sampling = new(SKCubicResampler.Mitchell);

    public Task<IReadOnlyList<RenderedArtwork>> RenderFromFrameAsync(IVideoFrame frame, Guid mediaItemId, CancellationToken cancellationToken)
    {
        var framePath = (frame as TemporaryVideoFrame)?.FilePath
            ?? throw new ArgumentException("Kare dosyası bu uygulamanın kare kaynağından gelmelidir.", nameof(frame));

        using var source = SKBitmap.Decode(framePath)
            ?? throw new InvalidOperationException("Kare görüntüsü okunamadı.");

        var relativeDirectory = ArtworkDirectory(mediaItemId);
        Directory.CreateDirectory(Path.Combine(paths.Cache, relativeDirectory));

        cancellationToken.ThrowIfCancellationRequested();
        var backdrop = WriteResized(source, Math.Min(BackdropMaxWidth, source.Width), Path.Combine(relativeDirectory, "backdrop.webp"), ArtworkType.Backdrop);

        cancellationToken.ThrowIfCancellationRequested();
        var poster = WritePoster(source, Path.Combine(relativeDirectory, "poster.webp"));

        cancellationToken.ThrowIfCancellationRequested();
        var thumb = WriteResized(source, Math.Min(ThumbMaxWidth, source.Width), Path.Combine(relativeDirectory, "thumb.webp"), ArtworkType.Thumb);

        return Task.FromResult<IReadOnlyList<RenderedArtwork>>([poster, backdrop, thumb]);
    }

    /// <summary><c>artwork\{id'nin son 2 hanesi}\{id}</c>: GUID v7'nin başı zamana bağlı olduğundan son haneler dağılımı sağlar.</summary>
    internal static string ArtworkDirectory(Guid mediaItemId)
    {
        var id = mediaItemId.ToString("N", CultureInfo.InvariantCulture);
        return Path.Combine("artwork", id[^2..], id);
    }

    private RenderedArtwork WritePoster(SKBitmap source, string relativePath)
    {
        // Yatay kareden ortalanmış 2:3 dikey kesit.
        var cropWidth = Math.Min(source.Width, (int)Math.Round(source.Height * 2 / 3.0));
        var cropHeight = Math.Min(source.Height, (int)Math.Round(cropWidth * 3 / 2.0));
        var left = (source.Width - cropWidth) / 2;
        var top = (source.Height - cropHeight) / 2;

        using var cropped = new SKBitmap();
        if (!source.ExtractSubset(cropped, new SKRectI(left, top, left + cropWidth, top + cropHeight)))
        {
            throw new InvalidOperationException("Poster kesiti alınamadı.");
        }

        var width = Math.Min(PosterMaxWidth, cropWidth);
        return WriteResized(cropped, width, relativePath, ArtworkType.Poster, (int)Math.Round(width * 3 / 2.0));
    }

    private RenderedArtwork WriteResized(SKBitmap source, int width, string relativePath, ArtworkType type, int? height = null)
    {
        var targetHeight = height ?? Math.Max(1, (int)Math.Round(source.Height * (width / (double)source.Width)));

        using var resized = source.Width == width && source.Height == targetHeight
            ? source.Copy()
            : source.Resize(new SKImageInfo(width, targetHeight), Sampling)
              ?? throw new InvalidOperationException("Görsel boyutlandırılamadı.");
        using var image = SKImage.FromBitmap(resized);
        using var data = image.Encode(SKEncodedImageFormat.Webp, WebpQuality)
            ?? throw new InvalidOperationException("WebP kodlanamadı.");

        var fullPath = Path.Combine(paths.Cache, relativePath);
        var temporaryPath = fullPath + ".tmp";
        using (var stream = File.Create(temporaryPath))
        {
            data.SaveTo(stream);
        }

        File.Move(temporaryPath, fullPath, overwrite: true);
        return new RenderedArtwork(type, relativePath, width, targetHeight);
    }
}
