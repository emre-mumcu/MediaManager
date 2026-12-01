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

    /// <summary>Yerel görsel için en büyük dosya (S12 ile aynı sınır).</summary>
    internal const long MaxSourceBytes = 20 * 1024 * 1024;

    /// <summary>Yerel görselin en fazla piksel sayısı (sıkıştırma bombasına karşı; ör. 8000×6000).</summary>
    internal const long MaxSourcePixels = 50_000_000;

    public Task<IReadOnlyList<RenderedArtwork>> RenderAsync(IVideoFrame frame, Guid mediaItemId, IReadOnlyCollection<ArtworkType> types, CancellationToken cancellationToken)
    {
        var framePath = (frame as TemporaryVideoFrame)?.FilePath
            ?? throw new ArgumentException("Kare dosyası bu uygulamanın kare kaynağından gelmelidir.", nameof(frame));

        using var source = SKBitmap.Decode(framePath)
            ?? throw new InvalidOperationException("Kare görüntüsü okunamadı.");
        return Task.FromResult<IReadOnlyList<RenderedArtwork>>(Render(source, mediaItemId, types, cancellationToken));
    }

    public Task<IReadOnlyList<RenderedArtwork>?> RenderFromFileAsync(string imagePath, Guid mediaItemId, IReadOnlyCollection<ArtworkType> types, CancellationToken cancellationToken)
    {
        try
        {
            var file = new FileInfo(imagePath);
            if (!file.Exists || file.Length > MaxSourceBytes)
            {
                return Task.FromResult<IReadOnlyList<RenderedArtwork>?>(null);
            }

            // Boyut çözmeden önce başlıktan okunur; çok büyük görsel belleğe açılmaz.
            using var codec = SKCodec.Create(imagePath);
            if (codec is null || (long)codec.Info.Width * codec.Info.Height > MaxSourcePixels)
            {
                return Task.FromResult<IReadOnlyList<RenderedArtwork>?>(null);
            }

            using var source = SKBitmap.Decode(codec);
            return Task.FromResult<IReadOnlyList<RenderedArtwork>?>(source is null ? null : Render(source, mediaItemId, types, cancellationToken));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Task.FromResult<IReadOnlyList<RenderedArtwork>?>(null);
        }
    }

    public Task<byte[]> RenderPreviewAsync(IVideoFrame frame, int maxWidth, CancellationToken cancellationToken)
    {
        var framePath = (frame as TemporaryVideoFrame)?.FilePath
            ?? throw new ArgumentException("Kare dosyası bu uygulamanın kare kaynağından gelmelidir.", nameof(frame));
        using var source = SKBitmap.Decode(framePath) ?? throw new InvalidOperationException("Kare görüntüsü okunamadı.");
        var width = Math.Min(maxWidth, source.Width);
        var height = Math.Max(1, (int)Math.Round(source.Height * (width / (double)source.Width)));
        using var resized = source.Resize(new SKImageInfo(width, height), Sampling) ?? throw new InvalidOperationException("Görsel boyutlandırılamadı.");
        using var image = SKImage.FromBitmap(resized);
        using var data = image.Encode(SKEncodedImageFormat.Webp, WebpQuality) ?? throw new InvalidOperationException("WebP kodlanamadı.");
        return Task.FromResult(data.ToArray());
    }

    public Task<string?> SaveUploadAsync(string sourcePath, Guid mediaItemId, ArtworkType type, CancellationToken cancellationToken)
    {
        var file = new FileInfo(sourcePath);
        if (!file.Exists || file.Length > MaxSourceBytes)
        {
            return Task.FromResult<string?>(null);
        }

        using var codec = SKCodec.Create(sourcePath);
        if (codec is null || (long)codec.Info.Width * codec.Info.Height > MaxSourcePixels)
        {
            return Task.FromResult<string?>(null);
        }

        using var source = SKBitmap.Decode(codec);
        if (source is null)
        {
            return Task.FromResult<string?>(null);
        }

        // Yalnızca pikseller yeniden kodlanır: EXIF, ICC dışı ekler ve dosyaya gizlenmiş veri taşınmaz.
        var directory = Path.Combine(paths.Uploads, "artwork");
        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, $"{mediaItemId:N}-{(type == ArtworkType.Poster ? "poster" : "backdrop")}.webp");
        using var image = SKImage.FromBitmap(source);
        using var data = image.Encode(SKEncodedImageFormat.Webp, 95) ?? throw new InvalidOperationException("WebP kodlanamadı.");
        var temporary = target + ".tmp";
        using (var stream = File.Create(temporary))
        {
            data.SaveTo(stream);
        }

        File.Move(temporary, target, overwrite: true);
        return Task.FromResult<string?>(target);
    }

    private List<RenderedArtwork> Render(SKBitmap source, Guid mediaItemId, IReadOnlyCollection<ArtworkType> types, CancellationToken cancellationToken)
    {
        var relativeDirectory = ArtworkDirectory(mediaItemId);
        Directory.CreateDirectory(Path.Combine(paths.Cache, relativeDirectory));
        var rendered = new List<RenderedArtwork>();
        foreach (var type in types.Distinct().Order())
        {
            cancellationToken.ThrowIfCancellationRequested();
            rendered.Add(type switch
            {
                ArtworkType.Poster => WritePoster(source, Path.Combine(relativeDirectory, "poster.webp")),
                ArtworkType.Backdrop => WriteResized(source, Math.Min(BackdropMaxWidth, source.Width), Path.Combine(relativeDirectory, "backdrop.webp"), ArtworkType.Backdrop),
                _ => WriteResized(source, Math.Min(ThumbMaxWidth, source.Width), Path.Combine(relativeDirectory, "thumb.webp"), ArtworkType.Thumb),
            });
        }

        return rendered;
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
