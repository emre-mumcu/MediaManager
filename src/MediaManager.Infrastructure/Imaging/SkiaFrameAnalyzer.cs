using MediaManager.Application.Artworks;
using SkiaSharp;

namespace MediaManager.Infrastructure.Imaging;

/// <summary>Bir görüntünün parlaklık istatistiklerini örnekleyerek hesaplar (siyah/tek renk kare tespiti).</summary>
internal static class SkiaFrameAnalyzer
{
    /// <summary>Kısa kenar boyunca alınacak yaklaşık örnek sayısı (~100×100 = 10.000 piksel).</summary>
    private const int SamplesPerShortSide = 100;

    public static FrameStatistics? Analyze(string imagePath)
    {
        using var bitmap = SKBitmap.Decode(imagePath);
        return bitmap is null ? null : Analyze(bitmap);
    }

    public static FrameStatistics Analyze(SKBitmap bitmap)
    {
        var step = Math.Max(1, Math.Min(bitmap.Width, bitmap.Height) / SamplesPerShortSide);
        double sum = 0, sumOfSquares = 0;
        long count = 0;

        for (var y = step / 2; y < bitmap.Height; y += step)
        {
            for (var x = step / 2; x < bitmap.Width; x += step)
            {
                var color = bitmap.GetPixel(x, y);
                var luma = (0.299 * color.Red) + (0.587 * color.Green) + (0.114 * color.Blue);
                sum += luma;
                sumOfSquares += luma * luma;
                count++;
            }
        }

        var mean = sum / count;
        var variance = Math.Max(0, (sumOfSquares / count) - (mean * mean));
        return new FrameStatistics(Math.Round(mean, 2), Math.Round(Math.Sqrt(variance), 2));
    }
}
