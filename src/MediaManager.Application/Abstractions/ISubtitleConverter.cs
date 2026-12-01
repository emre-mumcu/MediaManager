namespace MediaManager.Application.Abstractions;

/// <summary>Metin altyazısını WebVTT'ye çevirir (Architecture §6.7, FFmpeg).</summary>
public interface ISubtitleConverter
{
    /// <param name="sourcePath">Video (gömülü altyazı) veya altyazı dosyasının tam yolu.</param>
    /// <param name="streamIndex">Gömülü altyazının FFprobe akış indeksi; harici dosyada <see langword="null"/> (karakter kodlaması algılanır).</param>
    /// <param name="outputPath">Yazılacak <c>.vtt</c> dosyası.</param>
    /// <param name="cancellationToken">İptal.</param>
    /// <returns>Dönüştürme başarılıysa <see langword="true"/>.</returns>
    Task<bool> ConvertAsync(string sourcePath, int? streamIndex, string outputPath, CancellationToken cancellationToken);
}
