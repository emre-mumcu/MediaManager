using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Infrastructure.Processes;

namespace MediaManager.Infrastructure.FFmpeg;

/// <summary>FFprobe ile medya analizi (Architecture §6.3). Bozuk dosyalar başarısız sonuç döner, istisna fırlatmaz.</summary>
internal sealed class FfprobeClient(FfmpegEnvironment environment, ProcessRunner runner) : IMediaProbe
{
    /// <summary>Bozuk veya kötü niyetli dosyalarda takılmayı önler (Risks.md S11).</summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        (await environment.GetStatusAsync().WaitAsync(cancellationToken)).IsAvailable;

    public async Task<ProbeResult> ProbeAsync(string fullPath, CancellationToken cancellationToken)
    {
        var status = await environment.GetStatusAsync().WaitAsync(cancellationToken);
        if (!status.IsAvailable)
        {
            throw new InvalidOperationException("FFprobe kullanılamıyor.");
        }

        var result = await runner.RunAsync(
            status.Paths!.Ffprobe,
            ["-v", "error", .. FfmpegInput.LocalOnly, "-print_format", "json", "-show_format", "-show_streams", "-show_chapters", fullPath],
            Timeout,
            cancellationToken);

        if (result.TimedOut)
        {
            return ProbeResult.Failure("Analiz zaman aşımına uğradı.");
        }

        if (result.ExitCode != 0)
        {
            var reason = result.StandardError.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            return ProbeResult.Failure(reason ?? $"FFprobe çıkış kodu {result.ExitCode}.");
        }

        try
        {
            return FfprobeOutputParser.Parse(result.StandardOutput);
        }
        catch (JsonException)
        {
            return ProbeResult.Failure("FFprobe çıktısı okunamadı.");
        }
    }
}
