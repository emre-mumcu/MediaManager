using MediaManager.Application.Abstractions;
using MediaManager.Application.Security;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Application.Playback;

/// <summary>Oynatma başlangıcı: karar ve oynatılacak dosya.</summary>
public sealed record PlaybackStart(Guid FileId, PlaybackDecision Decision);

/// <summary>
/// <c>POST /api/playback/{itemId}/start</c> arkasındaki iş (Architecture §6.7, İB 7.2): dosyayı kullanıcının görebildiği öğelerden
/// seçer, kararı <see cref="PlaybackDecisionService"/> ile verir ve gerekçeleriyle loglar. DirectStream ve Transcode oturumları
/// İB 7.4–7.5'te bu kararın üzerine kurulur.
/// </summary>
public sealed partial class PlaybackStartService(
    IMediaDbContext db, MediaAccess access, IFfmpegConfiguration ffmpeg, ILogger<PlaybackStartService> logger)
{
    /// <param name="itemId">Oynatılan içerik.</param>
    /// <param name="fileId">Sürüm veya parça; yoksa ilk kullanılabilir dosya.</param>
    /// <param name="client">Tarayıcı yetenekleri.</param>
    /// <param name="audioStreamIndex">Seçilen ses akışı.</param>
    /// <param name="subtitleStreamIndex">Seçilen gömülü altyazı.</param>
    /// <param name="cancellationToken">İptal.</param>
    /// <returns>Öğe görünmüyorsa veya oynatılabilir dosyası yoksa <see langword="null"/>.</returns>
    public async Task<PlaybackStart?> StartAsync(
        Guid itemId, Guid? fileId, ClientProfile client, int? audioStreamIndex, int? subtitleStreamIndex, CancellationToken cancellationToken)
    {
        var context = await access.GetContextAsync(cancellationToken);
        var items = await access.ItemsAsync(cancellationToken);
        var files = await (
                from file in db.MediaFiles.AsNoTracking().Include(f => f.Streams)
                join item in items on file.MediaItemId equals item.Id
                join folder in db.LibraryFolders.AsNoTracking() on file.LibraryFolderId equals folder.Id
                where item.Id == itemId && file.State == MediaFileState.Present && folder.Status == SourceStatus.Online
                select file)
            .ToListAsync(cancellationToken);
        var chosen = files.FirstOrDefault(f => f.Id == fileId)
            ?? files.OrderBy(f => f.VersionLabel is null ? 0 : 1).ThenBy(f => f.PartNumber ?? 0).ThenBy(f => f.RelativePath, StringComparer.Ordinal).FirstOrDefault();
        if (chosen is null)
        {
            return null;
        }

        var source = new PlaybackSource(chosen.Container, Path.GetExtension(chosen.RelativePath), chosen.Bitrate, chosen.Streams, chosen.ProbedAt is not null && chosen.ProbeError is null);
        var limits = new PlaybackLimits(context.CanTranscode, context.MaxStreamingBitrate, (await ffmpeg.GetCurrentAsync(cancellationToken)).IsAvailable);
        var decision = PlaybackDecisionService.Decide(source, client, limits, audioStreamIndex, subtitleStreamIndex);
        LogDecision(logger, chosen.Id, context.UserId, decision.Method, string.Join(", ", decision.Reasons));
        return new PlaybackStart(chosen.Id, decision);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Oynatma kararı: dosya {FileId}, kullanıcı {UserId}: {Method} ({Reasons})")]
    private static partial void LogDecision(ILogger logger, Guid fileId, Guid userId, PlaybackMethod method, string reasons);
}
