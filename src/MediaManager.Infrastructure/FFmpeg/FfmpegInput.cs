namespace MediaManager.Infrastructure.FFmpeg;

/// <summary>
/// Medya girdisi için ortak FFmpeg/ffprobe seçenekleri (İB 11.2, Risks S5). Girdi yalnızca yerel dosya protokolüyle açılır:
/// medya klasöründeki bir oynatma listesi (HLS/concat) veya uzantısı değiştirilmiş bir dosya FFmpeg'e ağ isteği yaptıramaz.
/// Seçenek iç içe açılan girdilere de (playlist parçaları) uygulanır.
/// </summary>
internal static class FfmpegInput
{
    /// <summary>Her <c>-i</c> veya ffprobe girdisinden önce eklenir.</summary>
    internal static readonly string[] LocalOnly = ["-protocol_whitelist", "file"];
}
