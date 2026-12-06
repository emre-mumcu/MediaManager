using System.Globalization;
using System.Text;
using MediaManager.Application.Abstractions;
using MediaManager.Infrastructure.Processes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.FFmpeg;

/// <summary>Altyazı ayarları (<c>MediaManager:Subtitles</c>).</summary>
public sealed class SubtitleOptions
{
    public const string SectionName = "MediaManager:Subtitles";

    /// <summary>
    /// UTF-8 olmayan harici altyazının karakter kodlaması (FFmpeg/iconv adı). Türkçe SRT dosyalarının çoğu Windows-1254'tür;
    /// varsayılan <c>CP1254</c>.
    /// </summary>
    public string FallbackEncoding { get; set; } = "CP1254";
}

/// <summary>
/// FFmpeg ile WebVTT'ye çeviri (Architecture §6.7). Gömülü altyazıda dosyanın tamamı okunur (MKV'de altyazı paketleri dosyaya
/// dağılmıştır); bu yüzden süre sınırı uzundur. Harici dosya UTF-8 (veya BOM'lu) değilse <see cref="SubtitleOptions.FallbackEncoding"/>
/// ile okunur. ASS/SSA biçimlendirmesi düz metne indirgenir (P0 §7).
/// </summary>
internal sealed class FfmpegSubtitleConverter(
    FfmpegEnvironment environment,
    ProcessRunner runner,
    IOptions<SubtitleOptions> options,
    ILogger<FfmpegSubtitleConverter> logger) : ISubtitleConverter
{
    internal static readonly TimeSpan EmbeddedTimeout = TimeSpan.FromMinutes(10);
    internal static readonly TimeSpan ExternalTimeout = TimeSpan.FromMinutes(1);

    public async Task<bool> ConvertAsync(string sourcePath, int? streamIndex, string outputPath, CancellationToken cancellationToken)
    {
        var status = await environment.GetStatusAsync().WaitAsync(cancellationToken);
        if (!status.IsAvailable)
        {
            return false;
        }

        var arguments = new List<string> { "-hide_banner", "-nostdin", "-loglevel", "error", "-y" };
        if (streamIndex is null && !await IsUtf8Async(sourcePath, cancellationToken))
        {
            arguments.AddRange(["-sub_charenc", options.Value.FallbackEncoding]);
        }

        arguments.AddRange([.. FfmpegInput.LocalOnly, "-i", sourcePath, "-map", streamIndex is { } index ? $"0:{index.ToString(CultureInfo.InvariantCulture)}" : "0:s:0"]);
        arguments.AddRange(["-c:s", "webvtt", "-f", "webvtt", outputPath]);

        var result = await runner.RunAsync(status.Paths!.Ffmpeg, arguments, streamIndex is null ? ExternalTimeout : EmbeddedTimeout, cancellationToken);
        if (!result.Succeeded || !File.Exists(outputPath))
        {
            logger.LogWarning("Altyazı çevrilemedi: {Source} (akış {Stream}): {Error}", sourcePath, streamIndex, result.StandardError);
            return false;
        }

        return true;
    }

    /// <summary>BOM'lu (UTF-8/UTF-16) dosya veya geçerli UTF-8 baytları.</summary>
    internal static async Task<bool> IsUtf8Async(string path, CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        if (bytes is [0xEF, 0xBB, 0xBF, ..] or [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..])
        {
            return true;
        }

        try
        {
            _ = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetCharCount(bytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}
