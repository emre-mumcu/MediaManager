namespace MediaManager.Infrastructure.FFmpeg;

/// <summary>Bulunan FFmpeg ve FFprobe dosyalarının tam yolları.</summary>
internal sealed record FfmpegPaths(string Ffmpeg, string Ffprobe);

/// <summary>
/// FFmpeg'i bulur: önce yapılandırılmış dizin, sonra PATH (P0 §16). FFmpeg uygulamayla dağıtılmaz ve indirilmez.
/// Saf mantıktır; dosya varlığı dışarıdan verilen fonksiyonla sorgulanır.
/// </summary>
internal static class FfmpegLocator
{
    internal const string FfmpegFileName = "ffmpeg.exe";
    internal const string FfprobeFileName = "ffprobe.exe";

    /// <param name="configuredDirectory">Yapılandırmadaki dizin; boşsa yalnızca PATH aranır.</param>
    /// <param name="pathVariable">PATH ortam değişkeninin değeri.</param>
    /// <param name="fileExists">Dosya varlığı kontrolü.</param>
    /// <returns>İkisi de aynı dizinde bulunursa yollar; aksi halde <c>null</c>.</returns>
    public static FfmpegPaths? Locate(string? configuredDirectory, string? pathVariable, Func<string, bool> fileExists)
    {
        if (!string.IsNullOrWhiteSpace(configuredDirectory))
        {
            // Yapılandırılmış dizin açıkça verildiyse PATH'e düşülmez; yanlış yapılandırma görünür olmalı.
            return InDirectory(configuredDirectory.Trim(), fileExists);
        }

        foreach (var directory in (pathVariable ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var unquoted = directory.Trim('"');
            if (!Path.IsPathFullyQualified(unquoted))
            {
                // Göreli PATH girdileri çalışma dizinine bağlıdır; güvenlik nedeniyle yok sayılır.
                continue;
            }

            if (InDirectory(unquoted, fileExists) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static FfmpegPaths? InDirectory(string directory, Func<string, bool> fileExists)
    {
        var ffmpeg = Path.Combine(directory, FfmpegFileName);
        var ffprobe = Path.Combine(directory, FfprobeFileName);
        return fileExists(ffmpeg) && fileExists(ffprobe) ? new FfmpegPaths(ffmpeg, ffprobe) : null;
    }
}
