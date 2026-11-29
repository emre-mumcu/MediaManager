using MediaManager.Infrastructure.FFmpeg;

namespace MediaManager.Testing;

/// <summary>
/// Testlerin kullanacağı FFmpeg'i PATH'te arar. Bulunamazsa FFmpeg gerektiren testler atlanır (CLAUDE.md §7).
/// <c>MM_TEST_FFMPEG_DIR</c> ortam değişkeni ile başka bir dizin gösterilebilir.
/// </summary>
public static class FfmpegTestEnvironment
{
    public const string SkipReason = "FFmpeg bulunamadı (PATH veya MM_TEST_FFMPEG_DIR); FFmpeg gerektiren test atlandı.";

    private static readonly Lazy<FfmpegPaths?> Located = new(() =>
        FfmpegLocator.Locate(
            Environment.GetEnvironmentVariable("MM_TEST_FFMPEG_DIR"),
            Environment.GetEnvironmentVariable("PATH"),
            File.Exists));

    public static bool IsAvailable => Located.Value is not null;

    /// <summary>ffmpeg.exe ve ffprobe.exe'nin bulunduğu dizin; bulunamazsa <c>null</c>.</summary>
    public static string? Directory => Located.Value is { } paths ? Path.GetDirectoryName(paths.Ffmpeg) : null;

    public static string? FfmpegPath => Located.Value?.Ffmpeg;

    public static string? FfprobePath => Located.Value?.Ffprobe;
}
