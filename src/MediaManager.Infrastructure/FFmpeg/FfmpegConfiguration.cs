using MediaManager.Application.Abstractions;
using MediaManager.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;

namespace MediaManager.Infrastructure.FFmpeg;

/// <summary>
/// FFmpeg dizininin denetlenmesi ve kaydı (İB 5.2). Kayıt <c>appsettings.Local.json</c> dosyasına yazılır ve
/// <see cref="FfmpegEnvironment"/> yeniden yapılandırılır; uygulamayı yeniden başlatmak gerekmez.
/// </summary>
internal sealed class FfmpegConfiguration(
    FfmpegEnvironment environment,
    AppPaths paths,
    ILogger<FfmpegConfiguration> logger) : IFfmpegConfiguration
{
    internal const string DirectoryKey = FfmpegOptions.SectionName + ":" + nameof(FfmpegOptions.Directory);

    public async Task<FfmpegCheck> GetCurrentAsync(CancellationToken cancellationToken) =>
        ToCheck(await environment.GetStatusAsync());

    public async Task<FfmpegCheck> CheckAsync(string? directory, CancellationToken cancellationToken) =>
        ToCheck(await environment.ProbeAsync(Normalize(directory)));

    public async Task<FfmpegCheck> SaveAsync(string? directory, CancellationToken cancellationToken)
    {
        var normalized = Normalize(directory);
        await LocalSettingsFile.SetAsync(Path.Combine(paths.Data, LocalSettingsFile.FileName), DirectoryKey, normalized, cancellationToken);
        environment.Reconfigure(normalized);
        logger.LogInformation("FFmpeg dizini kaydedildi: {Directory}", normalized ?? "PATH");
        return ToCheck(await environment.GetStatusAsync());
    }

    private static string? Normalize(string? directory) => string.IsNullOrWhiteSpace(directory) ? null : directory.Trim();

    private static FfmpegCheck ToCheck(FfmpegStatus status) =>
        new(status.IsAvailable, status.Paths is { } found ? Path.GetDirectoryName(found.Ffmpeg) : null, status.VersionText);
}
