using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using MediaManager.Application.Abstractions;
using MediaManager.Infrastructure.FFmpeg;
using MediaManager.Infrastructure.Processes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.Streaming;

/// <summary><c>MediaManager:Streaming</c> ayarları (ADR-0019).</summary>
public sealed class StreamingOptions
{
    public const string SectionName = "MediaManager:Streaming";

    /// <summary>HLS segment süresi (saniye).</summary>
    public int SegmentSeconds { get; set; } = 6;

    /// <summary>Bu süre heartbeat veya dosya isteği gelmezse oturum kapatılır (saniye).</summary>
    public int SessionTimeoutSeconds { get; set; } = 60;

    /// <summary>Sunucudaki en fazla eşzamanlı oturum.</summary>
    public int MaxSessions { get; set; } = 6;

    /// <summary>Sunucudaki en fazla eşzamanlı video dönüştürme (P0 §15: 2).</summary>
    public int MaxTranscodes { get; set; } = 2;

    /// <summary>Video encoder'ı: <c>auto</c> (NVENC varsa NVENC, yoksa libx264), <c>nvenc</c> veya <c>libx264</c>.</summary>
    public string Encoder { get; set; } = "auto";

    /// <summary>Kullanıcı başına en fazla oturum; aşılırsa en eskisi kapatılır.</summary>
    public int MaxSessionsPerUser { get; set; } = 2;

    /// <summary>Oturum açmak için geçici dizinde gereken en az boş alan (GB).</summary>
    public double MinimumFreeDiskGigabytes { get; set; } = 5;

    /// <summary>Dosya isteğinin, dosya üretilene kadar bekleyeceği en uzun süre (saniye).</summary>
    public int FileWaitSeconds { get; set; } = 20;
}

/// <summary>
/// HLS oturumları (ADR-0019, İB 7.4): her oturum <c>{Transcoding}\{id}\</c> dizininde bir FFmpeg sürecidir (fMP4 segmentler,
/// <c>temp_file</c> ile yarım dosya sunulmaz). Süreçler Windows Job Object'tedir (<see cref="ProcessRunner"/>); sunucu ölürse
/// işletim sistemi kapatır. Sahibi dışındaki kullanıcıya dosya sunulmaz; dosya adı sabit kalıba uymalıdır.
/// </summary>
internal sealed partial class HlsSessionManager(
    FfmpegEnvironment environment,
    ProcessRunner runner,
    AppPaths paths,
    IOptionsMonitor<StreamingOptions> options,
    TimeProvider timeProvider,
    ILogger<HlsSessionManager> logger) : IStreamingSessions, IDisposable
{
    internal const string PlaylistName = "index.m3u8";

    /// <summary>Bir oturum en fazla bu kadar sürer (uzun film + duraklama); heartbeat zaman aşımı asıl sınırdır.</summary>
    private static readonly TimeSpan MaxProcessLifetime = TimeSpan.FromHours(12);

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Dönüştürmede çözücü ve filtre iş parçacığı sınırı. FFmpeg varsayılan olarak her çekirdek için tamponlu iş parçacığı açar; 4K kaynakta
    /// süreç başına ~800 MB tutuyordu. 4 ile ~600 MB, hız değişmeden (Performance.md, bellek notu).
    /// </summary>
    internal const int TranscodeThreads = 4;

    private readonly ConcurrentDictionary<Guid, Session> _sessions = new();
    private readonly Lock _startLock = new();

    private StreamingOptions Options => options.CurrentValue;

    public async Task<StreamStartResult> StartAsync(StreamRequest request, CancellationToken cancellationToken)
    {
        var status = await environment.GetStatusAsync().WaitAsync(cancellationToken);
        if (!status.IsAvailable)
        {
            return StreamStartResult.Failed(StreamStartError.Unavailable);
        }

        if (request.ReplacesSessionId is { } previous)
        {
            Stop(previous, request.UserId);
        }

        Session session;
        lock (_startLock)
        {
            foreach (var old in _sessions.Values.Where(s => s.UserId == request.UserId).OrderBy(s => s.StartedAt)
                         .SkipLast(Math.Max(0, Options.MaxSessionsPerUser - 1)).ToList())
            {
                Close(old, "kullanıcı oturum sınırı");
            }

            if (_sessions.Count >= Options.MaxSessions
                || (request.Video is not null && _sessions.Values.Count(s => s.Transcoding) >= Options.MaxTranscodes))
            {
                return StreamStartResult.Failed(StreamStartError.Busy);
            }

            if (!HasFreeSpace())
            {
                return StreamStartResult.Failed(StreamStartError.NoDiskSpace);
            }

            var id = Guid.CreateVersion7();
            var directory = Path.Combine(paths.Transcoding, id.ToString("N"));
            Directory.CreateDirectory(directory);
            session = new Session(id, request.UserId, directory, timeProvider.GetUtcNow(), new CancellationTokenSource()) { Transcoding = request.Video is not null };
            _sessions[id] = session;
        }

        var encoders = Encoders(status.NvencAvailable, request.Video is not null);
        session.Process = RunAsync(session, status.Paths!.Ffmpeg, encoders.Select(encoder => Arguments(request, encoder)).ToList());
        LogStarted(logger, session.Id, request.UserId, request.Start, request.TranscodeAudio, request.Video is null ? "copy" : encoders[0].ToString());
        return StreamStartResult.Started(session.Id, request.Video is null ? "copy" : encoders[0].ToString());
    }

    public async Task<string?> GetFileAsync(Guid sessionId, Guid userId, string fileName, CancellationToken cancellationToken)
    {
        if (!SessionFileName().IsMatch(fileName) || !_sessions.TryGetValue(sessionId, out var session) || session.UserId != userId)
        {
            return null;
        }

        session.Touch(timeProvider.GetUtcNow());
        var path = Path.Combine(session.Directory, fileName);
        var deadline = timeProvider.GetUtcNow().AddSeconds(Options.FileWaitSeconds);
        while (!File.Exists(path))
        {
            if (session.Process is { IsCompleted: true } || timeProvider.GetUtcNow() > deadline || !_sessions.ContainsKey(sessionId))
            {
                return File.Exists(path) ? path : null;
            }

            await Task.Delay(PollInterval, cancellationToken);
        }

        return path;
    }

    public bool Touch(Guid sessionId, Guid userId)
    {
        if (!_sessions.TryGetValue(sessionId, out var session) || session.UserId != userId)
        {
            return false;
        }

        session.Touch(timeProvider.GetUtcNow());
        return true;
    }

    public void Stop(Guid sessionId, Guid userId)
    {
        if (_sessions.TryGetValue(sessionId, out var session) && session.UserId == userId)
        {
            Close(session, "oynatıcı kapattı");
        }
    }

    /// <summary>Heartbeat süresi dolan oturumları kapatır (<see cref="HlsSessionJanitor"/> çağırır).</summary>
    internal void Sweep()
    {
        var limit = timeProvider.GetUtcNow().AddSeconds(-Options.SessionTimeoutSeconds);
        foreach (var session in _sessions.Values.Where(s => s.LastActivity < limit).ToList())
        {
            Close(session, "heartbeat zaman aşımı");
        }
    }

    /// <summary>Başlangıçta önceki çalışmadan kalan oturum dizinlerini siler (ADR-0019).</summary>
    internal void DeleteLeftovers()
    {
        if (!Directory.Exists(paths.Transcoding))
        {
            return;
        }

        foreach (var directory in Directory.EnumerateDirectories(paths.Transcoding))
        {
            TryDelete(directory);
        }
    }

    internal int ActiveCount => _sessions.Count;

    public void Dispose()
    {
        foreach (var session in _sessions.Values.ToList())
        {
            Close(session, "uygulama kapanıyor");
        }
    }

    /// <summary>
    /// FFmpeg argümanları: konuma hızlı atlama (<c>-ss</c> girişten önce), video kopyalanır, ses kopyalanır veya stereo AAC'ye çevrilir,
    /// fMP4 HLS (EVENT listesi, segmentler <c>seg_N.m4s</c>). Çıktı adları görelidir; süreç oturum dizininde çalışır (FFmpeg
    /// <c>init.mp4</c> dosyasını çalışma dizinine yazar).
    /// </summary>
    /// <summary>Denenecek encoder'lar sırayla: NVENC başlamazsa libx264 (otomatik geri düşme, Roadmap 7.5).</summary>
    internal IReadOnlyList<VideoEncoder> Encoders(bool nvencAvailable, bool transcode)
    {
        if (!transcode)
        {
            return [VideoEncoder.Copy];
        }

        return Options.Encoder.ToUpperInvariant() switch
        {
            "LIBX264" => [VideoEncoder.Libx264],
            "NVENC" => [VideoEncoder.Nvenc, VideoEncoder.Libx264],
            _ => nvencAvailable ? [VideoEncoder.Nvenc, VideoEncoder.Libx264] : [VideoEncoder.Libx264],
        };
    }

    internal string[] Arguments(StreamRequest request, VideoEncoder encoder = VideoEncoder.Copy)
    {
        var arguments = new List<string> { "-hide_banner", "-nostdin", "-loglevel", "error", "-y" };
        if (encoder == VideoEncoder.Nvenc)
        {
            // Çözme de GPU'da; kareler filtreler için sistem belleğine iner. Desteklenmeyen codec'te FFmpeg yazılıma döner.
            arguments.AddRange(["-hwaccel", "cuda"]);
        }

        if (request.Start > TimeSpan.Zero)
        {
            arguments.AddRange(["-ss", request.Start.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)]);
        }

        if (request.Video is not null && encoder != VideoEncoder.Copy)
        {
            var threads = TranscodeThreads.ToString(CultureInfo.InvariantCulture);
            arguments.AddRange(["-threads", threads, "-filter_threads", threads]);
        }

        arguments.AddRange([.. FfmpegInput.LocalOnly, "-i", request.SourcePath]);
        var video = request.VideoStreamIndex.ToString(CultureInfo.InvariantCulture);
        if (request.Video is { } target && encoder != VideoEncoder.Copy)
        {
            var scale = target.MaxHeight is { } height
                ? $"scale=-2:'min({height.ToString(CultureInfo.InvariantCulture)},ih)',"
                : string.Empty;
            var chain = $"{scale}format=yuv420p";
            if (target.BurnInSubtitleIndex is { } subtitle)
            {
                arguments.AddRange(["-filter_complex", $"[0:{video}][0:{subtitle.ToString(CultureInfo.InvariantCulture)}]overlay=eof_action=pass,{chain}[v]", "-map", "[v]"]);
            }
            else
            {
                arguments.AddRange(["-map", $"0:{video}", "-vf", chain]);
            }
        }
        else
        {
            arguments.AddRange(["-map", $"0:{video}"]);
        }

        if (request.AudioStreamIndex is { } audio)
        {
            arguments.AddRange(["-map", $"0:{audio.ToString(CultureInfo.InvariantCulture)}"]);
        }

        if (request.Video is { } goal && encoder != VideoEncoder.Copy)
        {
            arguments.AddRange(VideoEncoding(encoder, goal.BitrateKbps));
        }
        else
        {
            arguments.AddRange(["-c:v", "copy"]);
            if (string.Equals(request.VideoCodec, "hevc", StringComparison.Ordinal))
            {
                arguments.AddRange(["-tag:v", "hvc1"]);
            }
        }

        if (request.AudioStreamIndex is not null)
        {
            arguments.AddRange(request.TranscodeAudio ? ["-c:a", "aac", "-ac", "2", "-b:a", "192k"] : ["-c:a", "copy"]);
        }

        arguments.AddRange(
        [
            "-max_muxing_queue_size", "2048",
            "-f", "hls",
            "-hls_time", Options.SegmentSeconds.ToString(CultureInfo.InvariantCulture),
            "-hls_segment_type", "fmp4",
            "-hls_fmp4_init_filename", "init.mp4",
            "-hls_segment_filename", "seg_%d.m4s",
            "-hls_playlist_type", "event",
            "-hls_flags", "temp_file+independent_segments",
            PlaylistName,
        ]);
        return [.. arguments];
    }

    /// <summary>
    /// H.264 8 bit, sabit bit hızı hedefli VBR; segment sınırları için her <see cref="StreamingOptions.SegmentSeconds"/> saniyede anahtar kare.
    /// </summary>
    private string[] VideoEncoding(VideoEncoder encoder, int bitrateKbps)
    {
        var rate = bitrateKbps.ToString(CultureInfo.InvariantCulture) + "k";
        var max = (bitrateKbps * 3 / 2).ToString(CultureInfo.InvariantCulture) + "k";
        var buffer = (bitrateKbps * 2).ToString(CultureInfo.InvariantCulture) + "k";
        var keyframes = $"expr:gte(t,n_forced*{Options.SegmentSeconds.ToString(CultureInfo.InvariantCulture)})";
        string[] codec = encoder == VideoEncoder.Nvenc
            ? ["-c:v", "h264_nvenc", "-preset", "p4", "-rc", "vbr"]
            : ["-c:v", "libx264", "-preset", "veryfast"];
        return [.. codec, "-b:v", rate, "-maxrate", max, "-bufsize", buffer, "-profile:v", "high", "-force_key_frames", keyframes];
    }

    /// <summary>Encoder'ları sırayla dener: bir encoder ilk segmentten önce hatayla biterse sonraki denenir (NVENC → libx264).</summary>
    private async Task RunAsync(Session session, string ffmpeg, IReadOnlyList<string[]> attempts)
    {
        try
        {
            for (var i = 0; i < attempts.Count; i++)
            {
                var result = await runner.RunAsync(ffmpeg, attempts[i], MaxProcessLifetime, session.Cancellation.Token, session.Directory);
                if (result.Succeeded)
                {
                    return;
                }

                LogFailed(logger, session.Id, result.ExitCode, result.StandardError);
                if (i == attempts.Count - 1 || File.Exists(Path.Combine(session.Directory, "init.mp4")))
                {
                    return;
                }

                LogFallback(logger, session.Id);
            }
        }
        catch (OperationCanceledException)
        {
            // Oturum kapatıldı; süreç ProcessRunner tarafından sonlandırıldı.
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            LogFailed(logger, session.Id, -1, exception.Message);
        }
    }

    private bool HasFreeSpace()
    {
        Directory.CreateDirectory(paths.Transcoding);
        var root = Path.GetPathRoot(Path.GetFullPath(paths.Transcoding));
        if (string.IsNullOrEmpty(root))
        {
            return true;
        }

        try
        {
            return new DriveInfo(root).AvailableFreeSpace >= Options.MinimumFreeDiskGigabytes * 1024 * 1024 * 1024;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
        {
            // UNC veya erişilemeyen kök: kontrol yapılamaz, oturuma izin verilir.
            return true;
        }
    }

    private void Close(Session session, string reason)
    {
        if (!_sessions.TryRemove(session.Id, out _))
        {
            return;
        }

        session.Cancellation.Cancel();
        _ = Task.Run(async () =>
        {
            if (session.Process is { } process)
            {
                await process.ConfigureAwait(false);
            }

            session.Cancellation.Dispose();
            TryDelete(session.Directory);
        });
        LogClosed(logger, session.Id, reason);
    }

    private static void TryDelete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Dosya hâlâ açıksa bir sonraki başlangıçta silinir.
        }
    }

    [GeneratedRegex(@"^(index\.m3u8|init\.mp4|seg_\d{1,6}\.m4s)$", RegexOptions.CultureInvariant)]
    private static partial Regex SessionFileName();

    [LoggerMessage(Level = LogLevel.Information, Message = "HLS oturumu açıldı: {SessionId}, kullanıcı {UserId}, başlangıç {Start}, ses dönüştürme {TranscodeAudio}, video {Video}")]
    private static partial void LogStarted(ILogger logger, Guid sessionId, Guid userId, TimeSpan start, bool transcodeAudio, string video);

    [LoggerMessage(Level = LogLevel.Warning, Message = "HLS oturumu {SessionId}: NVENC başlamadı, libx264 ile yeniden deneniyor")]
    private static partial void LogFallback(ILogger logger, Guid sessionId);

    [LoggerMessage(Level = LogLevel.Information, Message = "HLS oturumu kapandı: {SessionId} ({Reason})")]
    private static partial void LogClosed(ILogger logger, Guid sessionId, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "HLS oturumu FFmpeg hatasıyla bitti: {SessionId} (çıkış {ExitCode}): {Error}")]
    private static partial void LogFailed(ILogger logger, Guid sessionId, int exitCode, string error);

    private sealed class Session(Guid id, Guid userId, string directory, DateTimeOffset startedAt, CancellationTokenSource cancellation)
    {
        private long _lastActivityTicks = startedAt.UtcTicks;

        public Guid Id { get; } = id;

        public Guid UserId { get; } = userId;

        public string Directory { get; } = directory;

        public DateTimeOffset StartedAt { get; } = startedAt;

        public CancellationTokenSource Cancellation { get; } = cancellation;

        public Task? Process { get; set; }

        /// <summary>Video yeniden kodlanıyor mu (dönüştürme sınırı).</summary>
        public bool Transcoding { get; init; }

        public DateTimeOffset LastActivity => new(Interlocked.Read(ref _lastActivityTicks), TimeSpan.Zero);

        public void Touch(DateTimeOffset now) => Interlocked.Exchange(ref _lastActivityTicks, now.UtcTicks);
    }
}

/// <summary>Video encoder'ı: kopyalama (DirectStream), NVENC (ADR-0006) veya libx264.</summary>
internal enum VideoEncoder
{
    Copy,
    Nvenc,
    Libx264,
}
