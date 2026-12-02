using MediaManager.Application.Abstractions;
using MediaManager.Application.Security;
using MediaManager.Domain.Common;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Application.Playback;

/// <summary>
/// Oynatma başlangıcı: karar, oynatılacak dosya ve (DirectStream'de) HLS oturumu. <c>Start</c> oturumun başladığı konumdur; oynatıcı
/// ekranda bu kaymayı ekler. <c>SessionError</c> oturum açılamadıysa nedenidir.
/// </summary>
public sealed record PlaybackStart(Guid FileId, PlaybackDecision Decision, Guid? SessionId = null, TimeSpan Start = default, StreamStartError? SessionError = null);

/// <summary>
/// <c>POST /api/playback/{itemId}/start</c> arkasındaki iş (Architecture §6.7, İB 7.2–7.4): dosyayı kullanıcının görebildiği
/// öğelerden seçer, kararı <see cref="PlaybackDecisionService"/> ile verir ve gerekçeleriyle loglar. DirectStream ve Transcode'da HLS oturumu açar
/// (<see cref="IStreamingSessions"/>); Transcode hedefi <see cref="TranscodeProfiles"/> ile seçilir (İB 7.5).
/// </summary>
public sealed partial class PlaybackStartService(
    IMediaDbContext db, MediaAccess access, IFfmpegConfiguration ffmpeg, IStreamingSessions sessions, PlaybackMonitor monitor,
    ILogger<PlaybackStartService> logger)
{
    /// <param name="itemId">Oynatılan içerik.</param>
    /// <param name="fileId">Sürüm veya parça; yoksa ilk kullanılabilir dosya.</param>
    /// <param name="client">Tarayıcı yetenekleri.</param>
    /// <param name="options">Seçilen ses/altyazı, başlangıç konumu ve önceki oturum.</param>
    /// <param name="cancellationToken">İptal.</param>
    /// <returns>Öğe görünmüyorsa veya oynatılabilir dosyası yoksa <see langword="null"/>.</returns>
    public async Task<PlaybackStart?> StartAsync(Guid itemId, Guid? fileId, ClientProfile client, PlaybackStartOptions options, CancellationToken cancellationToken)
    {
        var context = await access.GetContextAsync(cancellationToken);
        var items = await access.ItemsAsync(cancellationToken);
        var rows = await (
                from media in db.MediaFiles.AsNoTracking().Include(f => f.Streams)
                join item in items on media.MediaItemId equals item.Id
                join folder in db.LibraryFolders.AsNoTracking() on media.LibraryFolderId equals folder.Id
                where item.Id == itemId && media.State == MediaFileState.Present && folder.Status == SourceStatus.Online
                select new { File = media, Folder = folder })
            .ToListAsync(cancellationToken);
        var chosen = rows.FirstOrDefault(r => r.File.Id == fileId)
            ?? rows.OrderBy(r => r.File.VersionLabel is null ? 0 : 1).ThenBy(r => r.File.PartNumber ?? 0).ThenBy(r => r.File.RelativePath, StringComparer.Ordinal).FirstOrDefault();
        if (chosen is null)
        {
            return null;
        }

        var file = chosen.File;
        var source = new PlaybackSource(file.Container, Path.GetExtension(file.RelativePath), file.Bitrate, file.Streams, file.ProbedAt is not null && file.ProbeError is null);
        var limitKbps = TranscodeProfiles.EffectiveLimit(context.MaxStreamingBitrate, options.MaxBitrateKbps);
        var limits = new PlaybackLimits(context.CanTranscode, limitKbps, (await ffmpeg.GetCurrentAsync(cancellationToken)).IsAvailable);
        var decision = PlaybackDecisionService.Decide(source, client, limits, options.AudioStreamIndex, options.SubtitleStreamIndex);
        LogDecision(logger, file.Id, context.UserId, decision.Method, string.Join(", ", decision.Reasons));
        if (decision is not { Method: PlaybackMethod.DirectStream or PlaybackMethod.Transcode, VideoStreamIndex: { } videoIndex })
        {
            if (decision.Method == PlaybackMethod.DirectPlay)
            {
                monitor.Started(context.UserId, itemId, file.Id, decision, video: null);
            }

            return new PlaybackStart(file.Id, decision);
        }

        string fullPath;
        try
        {
            fullPath = chosen.Folder.ResolveFullPath(file.RelativePath);
        }
        catch (DomainException)
        {
            return null;
        }

        var start = file.DurationTicks is { } ticks ? TimeSpan.FromTicks(Math.Clamp(options.Start.Ticks, 0, ticks)) : TimeSpan.Zero;
        var codec = file.Streams.Single(s => s.StreamIndex == videoIndex).Codec;
        var burnIn = file.Streams.FirstOrDefault(s => s.StreamIndex == options.SubtitleStreamIndex && s.Type == MediaStreamType.Subtitle && s.IsImageSubtitle)?.StreamIndex;
        var video = decision.Method == PlaybackMethod.Transcode ? TranscodeProfiles.Choose(file.Bitrate, limitKbps, burnIn) : null;
        var result = await sessions.StartAsync(
            new StreamRequest(context.UserId, fullPath, videoIndex, codec, decision.AudioStreamIndex, decision.TranscodeAudio, start, options.ReplacesSessionId, video),
            cancellationToken);
        if (result.SessionId is not null)
        {
            monitor.Started(context.UserId, itemId, file.Id, decision, result.Video);
        }

        return new PlaybackStart(file.Id, decision, result.SessionId, start, result.Error);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Oynatma kararı: dosya {FileId}, kullanıcı {UserId}: {Method} ({Reasons})")]
    private static partial void LogDecision(ILogger logger, Guid fileId, Guid userId, PlaybackMethod method, string reasons);
}

/// <summary>
/// Oynatıcının seçimleri: ses ve gömülü altyazı akışı, başlangıç konumu, yerini alacağı önceki oturum ve seçilen kalitenin bit hızı
/// sınırı (kbps; <see langword="null"/> otomatik).
/// </summary>
public sealed record PlaybackStartOptions(
    int? AudioStreamIndex = null, int? SubtitleStreamIndex = null, TimeSpan Start = default, Guid? ReplacesSessionId = null, int? MaxBitrateKbps = null);
