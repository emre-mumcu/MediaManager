namespace MediaManager.Application.Abstractions;

/// <summary>
/// Uygulamanın kullandığı, çözümlenmiş mutlak dizin yolları (P0 §16).
/// Medya klasörleri bu yapının parçası değildir; uygulama yalnızca bu dizinlere yazar.
/// </summary>
/// <param name="Root">Veri kök dizini (ör. <c>C:\ProgramData\MediaManager</c>).</param>
/// <param name="Data">Veritabanı, Data Protection anahtarları, sertifika ve yerel ayarlar.</param>
/// <param name="Cache">Üretilen görseller ve thumbnail'ler.</param>
/// <param name="Uploads">Kullanıcının yüklediği görseller (yedeğe dahil).</param>
/// <param name="Transcoding">Geçici transcoding dosyaları.</param>
/// <param name="Backups">Yedekler.</param>
/// <param name="Logs">Log dosyaları.</param>
public sealed record AppPaths(
    string Root,
    string Data,
    string Cache,
    string Uploads,
    string Transcoding,
    string Backups,
    string Logs)
{
    /// <summary>Uygulama başlarken var olması gereken bütün dizinler.</summary>
    public IReadOnlyList<string> All => [Root, Data, Cache, Uploads, Transcoding, Backups, Logs];
}
