namespace MediaManager.Application.Administration;

/// <summary>FFmpeg kurulumunun durumu (sunucu bilgisi ekranı).</summary>
public sealed record FfmpegInfo(
    bool Available, string? FfmpegPath, string? VersionText, bool VersionSupported, bool NvencAvailable, string? Problem, string? NvencProblem);

/// <summary>Sunucu sertifikası: parmak izi (SHA-256, cihazda doğrulama için), geçerlilik sonu ve adları.</summary>
public sealed record CertificateInfo(string Sha256Thumbprint, DateTime NotAfterUtc, IReadOnlyList<string> Names);

/// <summary>Sunucu bilgisi (İB 10.1, P0 §13 "Server Information").</summary>
public sealed record ServerInfo(
    string AppVersion,
    string Runtime,
    string OperatingSystem,
    string MachineName,
    DateTime StartedAtUtc,
    string DataRoot,
    long DatabaseBytes,
    long? FreeDiskBytes,
    IReadOnlyList<string> ListenUrls,
    IReadOnlyList<string> LocalAddresses,
    CertificateInfo? Certificate,
    FfmpegInfo Ffmpeg);

/// <summary>Sunucunun çalışma ortamı bilgisini toplar; dinleme adresleri ve sertifika barındırma katmanından geldiği için Infrastructure'da uygulanır.</summary>
public interface IServerInfo
{
    Task<ServerInfo> GetAsync(CancellationToken cancellationToken);
}
