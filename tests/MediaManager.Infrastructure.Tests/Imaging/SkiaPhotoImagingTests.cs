using System.Diagnostics;
using MediaManager.Application.Abstractions;
using MediaManager.Domain.Photos;
using MediaManager.Infrastructure.Imaging;
using MediaManager.Testing;
using SkiaSharp;

namespace MediaManager.Infrastructure.Tests.Imaging;

/// <summary>
/// Fotoğraf hattı (İB 8.2, Phase 8 kabul 1 ve 2): EXIF yönü 1–8 olan sentetik JPEG'ler doğru yönde üretilir; büyük görsel
/// küçültülerek çözülür.
/// </summary>
public sealed class SkiaPhotoImagingTests : IDisposable
{
    private const int Width = 80;
    private const int Height = 40;

    private readonly TemporaryDirectory _directory = new("mm-photo-");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Every_exif_orientation_is_displayed_upright(int orientation)
    {
        var path = Path.Combine(_directory.Path, $"o{orientation}.jpg");
        File.WriteAllBytes(path, WithExifOrientation(EncodeStored(orientation), orientation));
        var imaging = new SkiaPhotoImaging(PathsUnder(_directory));

        var info = imaging.Read(path, new DateTime(2020, 1, 1));
        var grid = imaging.RenderGrid(path, Guid.CreateVersion7(), Ct);

        Assert.NotNull(info);
        Assert.Equal((Width, Height, orientation), (info.Width, info.Height, info.Orientation));
        Assert.Equal(TakenAtSource.FileModified, info.TakenAtSource);
        Assert.NotNull(grid);
        using var output = SKBitmap.Decode(Path.Combine(_directory.Combine("Cache"), grid.CachePath));
        Assert.Equal((Width, Height), (output.Width, output.Height));
        Assert.True(IsRed(output.GetPixel(Width / 4, Height / 4)), "Sol üst çeyrek kırmızı olmalı.");
        Assert.False(IsRed(output.GetPixel(Width * 3 / 4, Height * 3 / 4)), "Sağ alt çeyrek mavi olmalı.");
        Assert.False(IsRed(output.GetPixel(Width * 3 / 4, Height / 4)), "Sağ üst çeyrek mavi olmalı.");
    }

    [Fact]
    public void View_image_is_rendered_once_and_reused_while_the_source_is_unchanged()
    {
        var path = Path.Combine(_directory.Path, "view.jpg");
        File.WriteAllBytes(path, EncodeStored(1));
        var imaging = new SkiaPhotoImaging(PathsUnder(_directory));
        var id = Guid.CreateVersion7();

        var first = imaging.GetOrRenderView(path, id, DateTime.UtcNow.AddMinutes(-1), Ct);
        Assert.NotNull(first);
        var written = File.GetLastWriteTimeUtc(first);
        var second = imaging.GetOrRenderView(path, id, DateTime.UtcNow.AddMinutes(-1), Ct);

        Assert.Equal(first, second);
        Assert.Equal(written, File.GetLastWriteTimeUtc(second!));
    }

    [Fact]
    public void Non_image_file_is_not_decoded()
    {
        var path = Path.Combine(_directory.Path, "bozuk.jpg");
        File.WriteAllText(path, "görsel değil");
        var imaging = new SkiaPhotoImaging(PathsUnder(_directory));

        Assert.Null(imaging.Read(path, DateTime.Now));
        Assert.Null(imaging.RenderGrid(path, Guid.CreateVersion7(), Ct));
    }

    /// <summary>Phase 8 kabul 2 (P8): 100 MP JPEG ızgara görseli üretilirken bellek artışı 500 MB'ın altında kalır.</summary>
    [Fact]
    public async Task Hundred_megapixel_jpeg_is_decoded_at_reduced_scale()
    {
        var path = Path.Combine(_directory.Path, "buyuk.jpg");
        using (var bitmap = new SKBitmap(12_500, 8_000))
        {
            bitmap.Erase(new SKColor(30, 90, 160));
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 80);
            File.WriteAllBytes(path, data.ToArray());
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        var process = Process.GetCurrentProcess();
        process.Refresh();
        var before = process.PrivateMemorySize64;
        var peak = before;
        using var cts = new CancellationTokenSource();
        var sampler = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                process.Refresh();
                peak = Math.Max(peak, process.PrivateMemorySize64);
                await Task.Delay(5, CancellationToken.None);
            }
        }, CancellationToken.None);

        var grid = new SkiaPhotoImaging(PathsUnder(_directory)).RenderGrid(path, Guid.CreateVersion7(), Ct);
        cts.Cancel();
        await sampler;

        Assert.NotNull(grid);
        Assert.Equal(400, Math.Min(grid.Width, grid.Height));
        Assert.True(peak - before < 500L * 1024 * 1024, $"Bellek artışı {(peak - before) / 1024 / 1024} MB");
    }

    public void Dispose() => _directory.Dispose();

    private static bool IsRed(SKColor color) => color.Red > 150 && color.Blue < 100;

    /// <summary>
    /// Görüntülenecek (dik) görsel: sol üst çeyrek kırmızı, kalanı mavi. Dosyada saklanan pikseller, EXIF yönü uygulanınca bu görüntüyü
    /// verecek şekilde dönüştürülür (EXIF 2.32 tanımları).
    /// </summary>
    private static byte[] EncodeStored(int orientation)
    {
        var swap = orientation >= 5;
        var (ws, hs) = swap ? (Height, Width) : (Width, Height);
        using var stored = new SKBitmap(ws, hs);
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var color = x < Width / 2 && y < Height / 2 ? SKColors.Red : SKColors.Blue;
                var (sx, sy) = orientation switch
                {
                    2 => (Width - 1 - x, y),
                    3 => (Width - 1 - x, Height - 1 - y),
                    4 => (x, Height - 1 - y),
                    5 => (y, x),
                    6 => (y, hs - 1 - x),
                    7 => (ws - 1 - y, hs - 1 - x),
                    8 => (ws - 1 - y, x),
                    _ => (x, y),
                };
                stored.SetPixel(sx, sy, color);
            }
        }

        using var image = SKImage.FromBitmap(stored);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 100);
        return data.ToArray();
    }

    /// <summary>JPEG'in SOI işaretinden sonra yalnızca yön etiketi içeren bir EXIF (APP1) bölümü ekler.</summary>
    private static byte[] WithExifOrientation(byte[] jpeg, int orientation)
    {
        byte[] tiff =
        [
            (byte)'I', (byte)'I', 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00, // little-endian TIFF başlığı, IFD0 ofseti 8
            0x01, 0x00, // 1 girdi
            0x12, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, (byte)orientation, 0x00, 0x00, 0x00, // 0x0112 Orientation, SHORT, 1
            0x00, 0x00, 0x00, 0x00, // sonraki IFD yok
        ];
        byte[] header = [(byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0];
        var length = 2 + header.Length + tiff.Length;
        byte[] segment = [0xFF, 0xE1, (byte)(length >> 8), (byte)(length & 0xFF), .. header, .. tiff];
        return [.. jpeg[..2], .. segment, .. jpeg[2..]];
    }

    private static AppPaths PathsUnder(TemporaryDirectory directory)
    {
        var cache = directory.Combine("Cache");
        Directory.CreateDirectory(cache);
        return new AppPaths(directory.Path, directory.Path, cache, directory.Path, directory.Path, directory.Path, directory.Path);
    }
}
