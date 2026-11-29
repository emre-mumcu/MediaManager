namespace MediaManager.Infrastructure.FFmpeg;

/// <summary><c>MediaManager:FFmpeg</c> yapılandırma bölümü (P0 §16).</summary>
public sealed class FfmpegOptions
{
    public const string SectionName = "MediaManager:FFmpeg";

    /// <summary>
    /// <c>ffmpeg.exe</c> ve <c>ffprobe.exe</c> dosyalarını içeren dizin (ör. <c>C:\FFmpeg\bin</c>).
    /// Boşsa PATH ortam değişkeninde aranır.
    /// </summary>
    public string? Directory { get; set; }
}
