using System.Globalization;
using MediaManager.Application.Abstractions;
using MediaManager.Domain.Photos;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using SkiaSharp;

namespace MediaManager.Infrastructure.Imaging;

/// <summary>
/// Fotoğraf okuma ve önizleme (ADR-0020, Architecture §6.6). EXIF MetadataExtractor ile okunur; görüntü SkiaSharp ile hedef boyuta
/// yakın ölçekte çözülür (JPEG'de 1/2–1/8 çözme; 100 MP görsel belleğe tam açılmaz), EXIF yönü uygulanır ve WebP yazılır.
/// Dosyalar önce geçici adla yazılıp sonra yerine taşınır.
/// </summary>
internal sealed class SkiaPhotoImaging(AppPaths paths) : IPhotoImaging
{
    internal const int GridShortEdge = 400;
    internal const int ViewLongEdge = 2048;
    internal const int WebpQuality = 82;

    /// <summary>Çözülecek en büyük görsel (piksel); sıkıştırma bombasına karşı.</summary>
    internal const long MaxSourcePixels = 250_000_000;

    private static readonly SKSamplingOptions Sampling = new(SKCubicResampler.Mitchell);

    public PhotoInfo? Read(string fullPath, DateTime fileModifiedLocal)
    {
        int width, height;
        SKEncodedOrigin origin;
        using (var codec = SKCodec.Create(fullPath))
        {
            if (codec is null)
            {
                return null;
            }

            (width, height, origin) = (codec.Info.Width, codec.Info.Height, codec.EncodedOrigin);
        }

        if (SwapsAxes(origin))
        {
            (width, height) = (height, width);
        }

        var info = new PhotoInfo(width, height, (int)origin, fileModifiedLocal, TakenAtSource.FileModified);
        IReadOnlyList<MetadataExtractor.Directory> directories;
        try
        {
            directories = ImageMetadataReader.ReadMetadata(fullPath);
        }
        catch (Exception exception) when (exception is ImageProcessingException or IOException or MetadataException)
        {
            return info;
        }

        var ifd0 = directories.OfType<ExifIfd0Directory>().FirstOrDefault();
        var exif = directories.OfType<ExifSubIfdDirectory>().FirstOrDefault();
        var gps = directories.OfType<GpsDirectory>().FirstOrDefault()?.GetGeoLocation();

        DateTime? taken = null;
        if (exif is not null && exif.TryGetDateTime(ExifDirectoryBase.TagDateTimeOriginal, out var original))
        {
            taken = DateTime.SpecifyKind(original, DateTimeKind.Unspecified);
        }
        else if (ifd0 is not null && ifd0.TryGetDateTime(ExifDirectoryBase.TagDateTime, out var changed))
        {
            taken = DateTime.SpecifyKind(changed, DateTimeKind.Unspecified);
        }

        return info with
        {
            TakenAtLocal = taken ?? fileModifiedLocal,
            TakenAtSource = taken is null ? TakenAtSource.FileModified : TakenAtSource.Exif,
            CameraMake = ifd0?.GetString(ExifDirectoryBase.TagMake),
            CameraModel = ifd0?.GetString(ExifDirectoryBase.TagModel),
            LensModel = exif?.GetString(ExifDirectoryBase.TagLensModel),
            FocalLengthMm = Rational(exif, ExifDirectoryBase.TagFocalLength),
            Aperture = Rational(exif, ExifDirectoryBase.TagFNumber),
            ExposureTime = exif?.GetDescription(ExifDirectoryBase.TagExposureTime),
            Iso = exif is not null && exif.TryGetInt32(ExifDirectoryBase.TagIsoEquivalent, out var iso) ? iso : null,
            Latitude = gps?.Latitude,
            Longitude = gps?.Longitude,
        };
    }

    public RenderedPhoto? RenderGrid(string fullPath, Guid mediaItemId, CancellationToken cancellationToken)
    {
        var relativePath = Path.Combine(PhotoDirectory(mediaItemId), "grid.webp");
        return Render(fullPath, relativePath, (width, height) => (double)GridShortEdge / Math.Min(width, height));
    }

    public string? GetOrRenderView(string fullPath, Guid mediaItemId, DateTime sourceModifiedUtc, CancellationToken cancellationToken)
    {
        var relativePath = Path.Combine(PhotoDirectory(mediaItemId), "view.webp");
        var target = Path.Combine(paths.Cache, relativePath);
        var existing = new FileInfo(target);
        if (existing.Exists && existing.LastWriteTimeUtc >= sourceModifiedUtc)
        {
            return target;
        }

        return Render(fullPath, relativePath, (width, height) => (double)ViewLongEdge / Math.Max(width, height)) is null ? null : target;
    }

    /// <summary><c>photos\{id'nin son 2 hanesi}\{id}</c> (artwork dizini ile aynı dağılım).</summary>
    internal static string PhotoDirectory(Guid mediaItemId)
    {
        var id = mediaItemId.ToString("N", CultureInfo.InvariantCulture);
        return Path.Combine("photos", id[^2..], id);
    }

    private RenderedPhoto? Render(string fullPath, string relativePath, Func<int, int, double> scaleFor)
    {
        using var codec = SKCodec.Create(fullPath);
        if (codec is null || (long)codec.Info.Width * codec.Info.Height > MaxSourcePixels)
        {
            return null;
        }

        var scale = Math.Min(1, scaleFor(codec.Info.Width, codec.Info.Height));
        using var decoded = DecodeScaled(codec, scale);
        if (decoded is null)
        {
            return null;
        }

        // Çözme ölçeği hedefin üstünde kalabilir (JPEG 1/8 adımları); son boyut yeniden örneklenerek verilir.
        var width = Math.Max(1, (int)Math.Round(codec.Info.Width * scale));
        var height = Math.Max(1, (int)Math.Round(codec.Info.Height * scale));
        using var resized = decoded.Width == width && decoded.Height == height
            ? decoded.Copy()
            : decoded.Resize(new SKImageInfo(width, height), Sampling);
        if (resized is null)
        {
            return null;
        }

        using var oriented = Orient(resized, codec.EncodedOrigin);
        using var image = SKImage.FromBitmap(oriented);
        using var data = image.Encode(SKEncodedImageFormat.Webp, WebpQuality);
        if (data is null)
        {
            return null;
        }

        var target = Path.Combine(paths.Cache, relativePath);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temporary = $"{target}.{Guid.NewGuid():N}.tmp";
        using (var stream = File.Create(temporary))
        {
            data.SaveTo(stream);
        }

        File.Move(temporary, target, overwrite: true);
        return new RenderedPhoto(relativePath, oriented.Width, oriented.Height);
    }

    /// <summary>Kodlayıcının desteklediği, istenen ölçekten küçük olmayan en küçük ölçekte çözer.</summary>
    private static SKBitmap? DecodeScaled(SKCodec codec, double scale)
    {
        var full = codec.Info;
        var size = new SKSizeI(full.Width, full.Height);
        if (scale < 1)
        {
            var scaled = codec.GetScaledDimensions((float)scale);
            if (scaled.Width >= full.Width * scale && scaled.Height >= full.Height * scale && scaled.Width > 0 && scaled.Height > 0)
            {
                size = scaled;
            }
        }

        var info = new SKImageInfo(size.Width, size.Height, SKImageInfo.PlatformColorType, SKAlphaType.Premul);
        var bitmap = new SKBitmap(info);
        var result = codec.GetPixels(info, bitmap.GetPixels());
        if (result is SKCodecResult.Success or SKCodecResult.IncompleteInput)
        {
            return bitmap;
        }

        bitmap.Dispose();
        return null;
    }

    private static bool SwapsAxes(SKEncodedOrigin origin) =>
        origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

    /// <summary>EXIF yönünü (1–8) piksellere uygular.</summary>
    internal static SKBitmap Orient(SKBitmap source, SKEncodedOrigin origin)
    {
        var (w, h) = SwapsAxes(origin) ? (source.Height, source.Width) : (source.Width, source.Height);
        var matrix = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, w, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, w, -1, 0, h, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, h, 0, 0, 1),
            _ => SKMatrix.Identity,
        };

        var result = new SKBitmap(new SKImageInfo(w, h, source.ColorType, source.AlphaType));
        using var canvas = new SKCanvas(result);
        canvas.SetMatrix(matrix);
        using var image = SKImage.FromBitmap(source);
        canvas.DrawImage(image, 0, 0, SKSamplingOptions.Default);
        canvas.Flush();
        return result;
    }

    private static double? Rational(MetadataExtractor.Directory? directory, int tag) =>
        directory is not null && directory.TryGetRational(tag, out var value) && value.Denominator != 0 ? value.ToDouble() : null;
}
