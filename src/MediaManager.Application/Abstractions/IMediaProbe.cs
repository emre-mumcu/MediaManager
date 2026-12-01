using MediaManager.Domain.Media;

namespace MediaManager.Application.Abstractions;

/// <summary>Bir medya dosyasının analiz sonucu.</summary>
/// <param name="Error">Başarısızsa nedeni; başarılıysa <c>null</c>.</param>
/// <param name="Container">Container biçimi (FFprobe <c>format_name</c>).</param>
/// <param name="Duration">Süre.</param>
/// <param name="Bitrate">Toplam bit hızı (bit/sn).</param>
/// <param name="Streams">Akışlar.</param>
/// <param name="Tags">Kapsayıcının gömülü metadata etiketleri (başlık, yıl, tür, açıklama); yoksa <c>null</c>.</param>
/// <param name="Chapters">Bölüm işaretleri (İB 7.1); yoksa <c>null</c>.</param>
public sealed record ProbeResult(
    string? Error,
    string? Container,
    TimeSpan? Duration,
    long? Bitrate,
    IReadOnlyList<MediaStream> Streams,
    EmbeddedMetadata? Tags = null,
    IReadOnlyList<Chapter>? Chapters = null)
{
    public bool Succeeded => Error is null;

    public static ProbeResult Failure(string error) => new(error, null, null, null, []);
}

/// <summary>Medya dosyası analizi (FFprobe).</summary>
public interface IMediaProbe
{
    /// <summary>Analiz aracı kullanılabilir mi? Değilse dosyalar analiz edilmeden bırakılmalıdır.</summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);

    /// <summary>Dosyayı analiz eder. Bozuk dosya gibi dosyaya özgü hatalar istisna değil, başarısız sonuçtur.</summary>
    Task<ProbeResult> ProbeAsync(string fullPath, CancellationToken cancellationToken);
}
