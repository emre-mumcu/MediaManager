namespace MediaManager.Application.Abstractions;

/// <summary>HLS akış oturumu isteği (ADR-0019, İB 7.4).</summary>
/// <param name="UserId">Oturumun sahibi; dosyalar yalnızca ona sunulur.</param>
/// <param name="SourcePath">Video dosyasının tam yolu (veritabanından çözülmüş).</param>
/// <param name="VideoStreamIndex">Video akışı (FFprobe indeksi).</param>
/// <param name="VideoCodec">Video codec'i (HEVC fMP4'te <c>hvc1</c> etiketi ister).</param>
/// <param name="AudioStreamIndex">Ses akışı; yoksa sessiz.</param>
/// <param name="TranscodeAudio">Ses AAC'ye çevrilsin mi.</param>
/// <param name="Start">Akışın başlayacağı konum.</param>
/// <param name="ReplacesSessionId">Aynı oynatıcının önceki oturumu (sarma veya ses değişimi); kapatılır.</param>
/// <param name="Video">Video yeniden kodlanacaksa hedef (İB 7.5); <see langword="null"/> ise video kopyalanır (DirectStream).</param>
public sealed record StreamRequest(
    Guid UserId, string SourcePath, int VideoStreamIndex, string VideoCodec, int? AudioStreamIndex, bool TranscodeAudio, TimeSpan Start,
    Guid? ReplacesSessionId, VideoTranscode? Video = null);

/// <summary>Video dönüştürme hedefi (H.264 8 bit).</summary>
/// <param name="MaxHeight">En fazla yükseklik; kaynak daha küçükse büyütülmez. <see langword="null"/> kaynağın yüksekliği.</param>
/// <param name="BitrateKbps">Hedef video bit hızı (kbps).</param>
/// <param name="BurnInSubtitleIndex">Videoya gömülecek görüntü tabanlı altyazı akışı.</param>
public sealed record VideoTranscode(int? MaxHeight, int BitrateKbps, int? BurnInSubtitleIndex = null);

/// <summary>Oturum açılamama nedeni; arayüz kullanıcının dilinde gösterir.</summary>
public enum StreamStartError
{
    /// <summary>Eşzamanlı oturum sınırı dolu.</summary>
    Busy = 1,

    /// <summary>Geçici dizinde yeterli boş alan yok.</summary>
    NoDiskSpace = 2,

    /// <summary>FFmpeg kullanılamıyor.</summary>
    Unavailable = 3,
}

/// <summary>Açılan oturum veya hata; <c>Video</c> videonun işlenişi (<c>copy</c>, <c>Nvenc</c>, <c>Libx264</c>; aktif yayınlar görünümü).</summary>
public sealed record StreamStartResult(Guid? SessionId, StreamStartError? Error, string? Video = null)
{
    public static StreamStartResult Started(Guid sessionId, string? video = null) => new(sessionId, null, video);

    public static StreamStartResult Failed(StreamStartError error) => new(null, error);
}

/// <summary>
/// HLS oturumları (ADR-0019): FFmpeg süreci, geçici dizin, sahiplik, heartbeat ve temizlik. Uygulama Infrastructure'dadır
/// (süreç ve dosya sistemi); oynatma kararı ve erişim denetimi Application'da kalır.
/// </summary>
public interface IStreamingSessions
{
    Task<StreamStartResult> StartAsync(StreamRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Oturum dosyasının tam yolu; dosya henüz üretilmediyse bir süre beklenir. Oturum yoksa, başka kullanıcınınsa veya ad
    /// izinli kalıba uymuyorsa <see langword="null"/>.
    /// </summary>
    Task<string?> GetFileAsync(Guid sessionId, Guid userId, string fileName, CancellationToken cancellationToken);

    /// <summary>Heartbeat; oturum yoksa veya başkasınınsa <see langword="false"/>.</summary>
    bool Touch(Guid sessionId, Guid userId);

    /// <summary>Oturumu kapatır (sekme kapandı, başka içerik açıldı).</summary>
    void Stop(Guid sessionId, Guid userId);
}
