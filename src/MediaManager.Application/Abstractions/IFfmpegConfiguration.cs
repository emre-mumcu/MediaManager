namespace MediaManager.Application.Abstractions;

/// <summary>FFmpeg denetiminin sonucu.</summary>
/// <param name="IsAvailable">ffmpeg.exe ve ffprobe.exe bulundu ve çalıştı.</param>
/// <param name="Directory">Bulundukları dizin; bulunamadıysa <see langword="null"/>.</param>
/// <param name="Version">FFmpeg'in bildirdiği sürüm metni.</param>
public sealed record FfmpegCheck(bool IsAvailable, string? Directory, string? Version);

/// <summary>
/// FFmpeg konumu (P0 §16): uygulamayla dağıtılmaz, yapılandırmadan okunur. İlk kurulum sihirbazı dizini denetler ve
/// kaydeder; kayıt veri dizinindeki <c>appsettings.Local.json</c> dosyasına yapılır ve yeniden başlatmadan uygulanır.
/// </summary>
public interface IFfmpegConfiguration
{
    /// <summary>Şu an kullanılan FFmpeg.</summary>
    Task<FfmpegCheck> GetCurrentAsync(CancellationToken cancellationToken);

    /// <summary>Verilen dizini (boşsa PATH'i) değişiklik yapmadan denetler.</summary>
    Task<FfmpegCheck> CheckAsync(string? directory, CancellationToken cancellationToken);

    /// <summary>Dizini kaydeder (boşsa PATH kullanılır) ve hemen uygular.</summary>
    Task<FfmpegCheck> SaveAsync(string? directory, CancellationToken cancellationToken);
}
