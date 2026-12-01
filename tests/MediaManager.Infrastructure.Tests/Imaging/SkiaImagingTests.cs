using MediaManager.Application.Artworks;
using MediaManager.Application.Abstractions;
using MediaManager.Domain.Artworks;
using MediaManager.Infrastructure.FFmpeg;
using MediaManager.Infrastructure.Imaging;
using MediaManager.Testing;
using SkiaSharp;

namespace MediaManager.Infrastructure.Tests.Imaging;

public sealed class SkiaImagingTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new("mm-skia-");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Black_frame_has_zero_luma_and_no_variation()
    {
        using var bitmap = Solid(320, 180, SKColors.Black);

        Assert.Equal(new FrameStatistics(0, 0), SkiaFrameAnalyzer.Analyze(bitmap));
    }

    [Fact]
    public void Uniform_gray_is_bright_but_flat_and_checkerboard_is_varied()
    {
        using var gray = Solid(320, 180, new SKColor(128, 128, 128));
        using var checker = Checkerboard(320, 180);

        var grayStatistics = SkiaFrameAnalyzer.Analyze(gray);
        var checkerStatistics = SkiaFrameAnalyzer.Analyze(checker);

        Assert.InRange(grayStatistics.MeanLuma, 127, 129);
        Assert.False(FrameSelectionPolicy.IsUsable(grayStatistics));
        Assert.True(FrameSelectionPolicy.IsUsable(checkerStatistics));
    }

    [Theory]
    [InlineData(1920, 1080, 1920, 1080, 600, 900, 400, 225)]
    [InlineData(3840, 2160, 1920, 1080, 600, 900, 400, 225)]
    [InlineData(160, 90, 160, 90, 60, 90, 160, 90)] // küçük kaynak büyütülmez
    public async Task Renderer_writes_webp_files_with_expected_sizes(
        int sourceWidth, int sourceHeight,
        int backdropWidth, int backdropHeight,
        int posterWidth, int posterHeight,
        int thumbWidth, int thumbHeight)
    {
        var paths = PathsUnder(_directory);
        using var frame = FrameFile(Checkerboard(sourceWidth, sourceHeight));
        var itemId = Guid.CreateVersion7();

        var rendered = await new SkiaArtworkRenderer(paths).RenderAsync(frame, itemId, [ArtworkType.Poster, ArtworkType.Backdrop, ArtworkType.Thumb], Ct);

        Assert.Equal((backdropWidth, backdropHeight), Size(rendered, ArtworkType.Backdrop));
        Assert.Equal((posterWidth, posterHeight), Size(rendered, ArtworkType.Poster));
        Assert.Equal((thumbWidth, thumbHeight), Size(rendered, ArtworkType.Thumb));

        foreach (var artwork in rendered)
        {
            Assert.False(Path.IsPathRooted(artwork.CachePath));
            using var codec = SKCodec.Create(Path.Combine(paths.Cache, artwork.CachePath));
            Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
            Assert.Equal((artwork.Width, artwork.Height), (codec.Info.Width, codec.Info.Height));
        }

        Assert.Empty(Directory.GetFiles(paths.Cache, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Rendering_again_overwrites_files_in_place()
    {
        var paths = PathsUnder(_directory);
        var itemId = Guid.CreateVersion7();
        var renderer = new SkiaArtworkRenderer(paths);

        using (var first = FrameFile(Checkerboard(320, 180)))
        {
            await renderer.RenderAsync(first, itemId, [ArtworkType.Poster, ArtworkType.Backdrop, ArtworkType.Thumb], Ct);
        }

        using var second = FrameFile(Checkerboard(640, 360));
        var rendered = await renderer.RenderAsync(second, itemId, [ArtworkType.Poster, ArtworkType.Backdrop, ArtworkType.Thumb], Ct);

        Assert.Equal(3, Directory.GetFiles(Path.Combine(paths.Cache, SkiaArtworkRenderer.ArtworkDirectory(itemId))).Length);
        Assert.Equal((400, 225), Size(rendered, ArtworkType.Thumb));
    }

    public void Dispose() => _directory.Dispose();

    private static (int, int) Size(IReadOnlyList<RenderedArtwork> rendered, ArtworkType type)
    {
        var artwork = rendered.Single(a => a.Type == type);
        return (artwork.Width, artwork.Height);
    }

    private TemporaryVideoFrame FrameFile(SKBitmap bitmap)
    {
        var path = _directory.Combine($"{Guid.NewGuid():N}.png");
        using (bitmap)
        using (var image = SKImage.FromBitmap(bitmap))
        using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
        using (var stream = File.Create(path))
        {
            data.SaveTo(stream);
        }

        return new TemporaryVideoFrame(path, TimeSpan.FromSeconds(60), new FrameStatistics(100, 50));
    }

    private static SKBitmap Solid(int width, int height, SKColor color)
    {
        var bitmap = new SKBitmap(width, height);
        bitmap.Erase(color);
        return bitmap;
    }

    private static SKBitmap Checkerboard(int width, int height)
    {
        var bitmap = new SKBitmap(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bitmap.SetPixel(x, y, ((x / 10) + (y / 10)) % 2 == 0 ? SKColors.White : SKColors.DarkBlue);
            }
        }

        return bitmap;
    }

    /// <summary>İB 6.6a: yerel görsel olmayan, boş veya eksik dosyadan görsel üretilmez (kareye dönülür).</summary>
    [Fact]
    public async Task Local_file_that_is_not_an_image_yields_nothing()
    {
        var fake = Path.Combine(_directory.Path, "poster.jpg");
        await File.WriteAllTextAsync(fake, "bu bir görsel değil", TestContext.Current.CancellationToken);
        var renderer = new SkiaArtworkRenderer(PathsUnder(_directory));

        Assert.Null(await renderer.RenderFromFileAsync(fake, Guid.CreateVersion7(), [ArtworkType.Poster], TestContext.Current.CancellationToken));
        Assert.Null(await renderer.RenderFromFileAsync(Path.Combine(_directory.Path, "yok.jpg"), Guid.CreateVersion7(), [ArtworkType.Poster], TestContext.Current.CancellationToken));
    }

    private static AppPaths PathsUnder(TemporaryDirectory directory)
    {
        var cache = directory.Combine("Cache");
        Directory.CreateDirectory(cache);
        return new AppPaths(directory.Path, directory.Path, cache, directory.Path, directory.Path, directory.Path, directory.Path);
    }
}
