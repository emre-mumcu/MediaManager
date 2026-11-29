using MediaManager.Infrastructure.Processes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.FFmpeg;

/// <summary>FFmpeg kurulumunun tespit edilen durumu.</summary>
/// <param name="Paths">Bulunan dosyalar; bulunamadıysa <c>null</c>.</param>
/// <param name="VersionText">FFmpeg'in bildirdiği sürüm metni.</param>
/// <param name="Version">Sayısal sürüm; git derlemelerinde <c>null</c>.</param>
/// <param name="NvencAvailable">NVENC tek karelik kodlama sınamasını geçti mi.</param>
/// <param name="Problem">FFmpeg kullanılamıyorsa nedeni.</param>
/// <param name="NvencProblem">NVENC kullanılamıyorsa FFmpeg'in verdiği neden (ör. sürücü sürümü yetersiz).</param>
internal sealed record FfmpegStatus(
    FfmpegPaths? Paths,
    string? VersionText,
    Version? Version,
    bool NvencAvailable,
    string? Problem,
    string? NvencProblem = null)
{
    public bool IsAvailable => Paths is not null && Problem is null;

    public bool IsVersionSupported => Version is null || Version >= FfmpegVersion.Minimum;
}

/// <summary>
/// FFmpeg'i bulur, sürümünü okur ve NVENC'in gerçekten kullanılabilir olup olmadığını tek karelik bir
/// kodlama denemesiyle sınar (ADR-0006). Sonuç ilk kullanımda hesaplanır ve önbelleğe alınır.
/// </summary>
internal sealed class FfmpegEnvironment(
    IOptions<FfmpegOptions> options,
    ProcessRunner processRunner,
    ILogger<FfmpegEnvironment> logger)
{
    internal static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(20);

    /// <summary>NVENC sınaması: 256×144 siyah tek kare, çıktı atılır.</summary>
    internal static readonly string[] NvencTestArguments =
    [
        "-hide_banner", "-nostdin", "-loglevel", "error",
        "-f", "lavfi", "-i", "color=c=black:s=256x144:d=0.1",
        "-frames:v", "1", "-c:v", "h264_nvenc", "-f", "null", "-",
    ];

    private volatile Lazy<Task<FfmpegStatus>> _status = new(() => DetectAsync(options.Value.Directory, processRunner, logger));

    public Task<FfmpegStatus> GetStatusAsync() => _status.Value;

    /// <summary>Verilen dizini (boşsa PATH'i) mevcut durumu değiştirmeden denetler (kurulum sihirbazı).</summary>
    public Task<FfmpegStatus> ProbeAsync(string? directory) => DetectAsync(directory, processRunner, logger);

    /// <summary>
    /// Yeni dizini uygular (İB 5.2): durum bir sonraki kullanımda yeniden tespit edilir. Devam eden işler eski yolla
    /// biter; yenileri yeni yolu kullanır.
    /// </summary>
    public void Reconfigure(string? directory) =>
        _status = new Lazy<Task<FfmpegStatus>>(() => DetectAsync(directory, processRunner, logger));

    private static async Task<FfmpegStatus> DetectAsync(string? directory, ProcessRunner runner, ILogger logger)
    {
        var paths = FfmpegLocator.Locate(directory, Environment.GetEnvironmentVariable("PATH"), File.Exists);
        if (paths is null)
        {
            var where = string.IsNullOrWhiteSpace(directory) ? "PATH" : directory;
            logger.LogWarning("FFmpeg bulunamadı ({Location}). Medya analizi ve oynatma dönüştürmeleri kullanılamaz.", where);
            return new FfmpegStatus(null, null, null, NvencAvailable: false, Problem: $"ffmpeg.exe ve ffprobe.exe bulunamadı ({where}).");
        }

        try
        {
            var versionResult = await runner.RunAsync(paths.Ffmpeg, ["-hide_banner", "-version"], ProbeTimeout, CancellationToken.None);
            var (text, number) = FfmpegVersion.Parse(versionResult.StandardOutput);
            if (!versionResult.Succeeded || text is null)
            {
                logger.LogWarning("FFmpeg sürümü okunamadı: {Ffmpeg}", paths.Ffmpeg);
                return new FfmpegStatus(paths, null, null, NvencAvailable: false, Problem: "FFmpeg sürümü okunamadı.");
            }

            var nvenc = await runner.RunAsync(paths.Ffmpeg, NvencTestArguments, ProbeTimeout, CancellationToken.None);
            var nvencProblem = nvenc.Succeeded ? null : NvencFailureReason(nvenc);

            logger.LogInformation("FFmpeg {Version} bulundu: {Ffmpeg}", text, paths.Ffmpeg);
            if (nvencProblem is null)
            {
                logger.LogInformation("NVENC kullanılabilir");
            }
            else
            {
                logger.LogWarning("NVENC kullanılamıyor, yazılım encoder'ı kullanılacak. Neden: {NvencProblem}", nvencProblem);
            }

            return new FfmpegStatus(paths, text, number, nvenc.Succeeded, Problem: null, nvencProblem);
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or IOException)
        {
            logger.LogWarning(exception, "FFmpeg çalıştırılamadı: {Ffmpeg}", paths.Ffmpeg);
            return new FfmpegStatus(paths, null, null, NvencAvailable: false, Problem: "FFmpeg çalıştırılamadı.");
        }
    }

    internal const int MaxProblemLength = 300;

    /// <summary>
    /// FFmpeg hata çıktısından en açıklayıcı satırı seçer: sürücüyle ilgili satır varsa onu, yoksa ilk satırı.
    /// Ör. "The minimum required Nvidia driver for nvenc is 610.00 or newer".
    /// </summary>
    internal static string NvencFailureReason(ProcessResult result)
    {
        if (result.TimedOut)
        {
            return "NVENC sınaması zaman aşımına uğradı.";
        }

        var lines = result.StandardError
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.StartsWith("[", StringComparison.Ordinal) &&line.IndexOf("] ", StringComparison.Ordinal) is var end and > 0 ? line[(end + 2)..] : line)
            .ToList();

        var reason = lines.FirstOrDefault(line => line.Contains("driver", StringComparison.OrdinalIgnoreCase))
            ?? lines.FirstOrDefault()
            ?? $"FFmpeg çıkış kodu {result.ExitCode}.";

        return reason.Length <= MaxProblemLength ? reason : reason[..MaxProblemLength];
    }
}
