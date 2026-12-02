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
    IOptions<StreamingOptions> options,
    TimeProvider timeProvider,
    ILogger<HlsSessionManager> logger) : IStreamingSessions, IDisposable
{
    internal const string PlaylistName = "index.m3u8";

    /// <summary>Bir oturum en fazla bu kadar sürer (uzun film + duraklama); heartbeat zaman aşımı asıl sınırdır.</summary>
    private static readonly TimeSpan MaxProcessLifetime = TimeSpan.FromHours(12);

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);

    private readonly ConcurrentDictionary<Guid, Session> _sessions = new();
    private readonly Lock _startLock = new();

    private StreamingOptions Options => options.Value;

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

            if (_sessions.Count >= Options.MaxSessions)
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
            session = new Session(id, request.UserId, directory, timeProvider.GetUtcNow(), new CancellationTokenSource());
            _sessions[id] = session;
        }

        session.Process = RunAsync(session, status.Paths!.Ffmpeg, Arguments(request));
        LogStarted(logger, session.Id, request.UserId, request.Start, request.TranscodeAudio);
        return StreamStartResult.Started(session.Id);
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
    internal string[] Arguments(StreamRequest request)
    {
        var arguments = new List<string> { "-hide_banner", "-nostdin", "-loglevel", "error", "-y" };
        if (request.Start > TimeSpan.Zero)
        {
            arguments.AddRange(["-ss", request.Start.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)]);
        }

        arguments.AddRange(["-i", request.SourcePath, "-map", $"0:{request.VideoStreamIndex.ToString(CultureInfo.InvariantCulture)}"]);
        if (request.AudioStreamIndex is { } audio)
        {
            arguments.AddRange(["-map", $"0:{audio.ToString(CultureInfo.InvariantCulture)}"]);
        }

        arguments.AddRange(["-c:v", "copy"]);
        if (string.Equals(request.VideoCodec, "hevc", StringComparison.Ordinal))
        {
            arguments.AddRange(["-tag:v", "hvc1"]);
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

    private async Task RunAsync(Session session, string ffmpeg, string[] arguments)
    {
        try
        {
            var result = await runner.RunAsync(ffmpeg, arguments, MaxProcessLifetime, session.Cancellation.Token, session.Directory);
            if (!result.Succeeded)
            {
                LogFailed(logger, session.Id, result.ExitCode, result.StandardError);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "HLS oturumu açıldı: {SessionId}, kullanıcı {UserId}, başlangıç {Start}, ses dönüştürme {TranscodeAudio}")]
    private static partial void LogStarted(ILogger logger, Guid sessionId, Guid userId, TimeSpan start, bool transcodeAudio);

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

        public DateTimeOffset LastActivity => new(Interlocked.Read(ref _lastActivityTicks), TimeSpan.Zero);

        public void Touch(DateTimeOffset now) => Interlocked.Exchange(ref _lastActivityTicks, now.UtcTicks);
    }
}
