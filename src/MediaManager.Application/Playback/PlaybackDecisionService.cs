using MediaManager.Domain.Media;

namespace MediaManager.Application.Playback;

/// <summary>
/// Tarayıcının bildirdiği oynatma yetenekleri (Architecture §6.7). Anahtarlar küçük harflidir:
/// kapsayıcı <c>mp4</c>, <c>webm</c>, <c>matroska</c>; video <c>h264</c>, <c>h264-10</c>, <c>hevc</c>, <c>hevc-10</c>, <c>av1</c>,
/// <c>av1-10</c>, <c>vp9</c>, <c>vp9-10</c>; ses <c>aac</c>, <c>mp3</c>, <c>ac3</c>, <c>eac3</c>, <c>opus</c>, <c>flac</c>, <c>vorbis</c>.
/// <c>AdaptiveStreaming</c>: HLS oynatılabilir mi (MediaSource ile hls.js veya yerel HLS).
/// </summary>
public sealed record ClientProfile(
    IReadOnlySet<string> Containers, IReadOnlySet<string> VideoCodecs, IReadOnlySet<string> AudioCodecs, bool AdaptiveStreaming)
{
    /// <summary>Bir küme alanında kabul edilen en fazla anahtar; istemciden gelen veri sınırlanır.</summary>
    public const int MaxKeys = 32;

    /// <summary>İstemci verisinden profil: bilinmeyen anahtarlar atılır, harfler küçültülür (ordinal).</summary>
    public static ClientProfile From(IEnumerable<string>? containers, IEnumerable<string>? video, IEnumerable<string>? audio, bool adaptiveStreaming) =>
        new(Clean(containers, PlaybackCodecs.ContainerKeys), Clean(video, PlaybackCodecs.VideoKeys), Clean(audio, PlaybackCodecs.AudioKeys), adaptiveStreaming);

    private static HashSet<string> Clean(IEnumerable<string>? values, IReadOnlySet<string> known) =>
        (values ?? []).Take(MaxKeys).Select(value => value.Trim().ToLowerInvariant()).Where(known.Contains).ToHashSet(StringComparer.Ordinal);
}

/// <summary>Oynatma yöntemi (Architecture §6.7).</summary>
public enum PlaybackMethod
{
    /// <summary>Dosya olduğu gibi gönderilir (HTTP Range).</summary>
    DirectPlay = 1,

    /// <summary>Video kopyalanır; kapsayıcı değişir, ses gerekirse AAC'ye çevrilir (HLS).</summary>
    DirectStream = 2,

    /// <summary>Video yeniden kodlanır (HLS).</summary>
    Transcode = 3,

    /// <summary>Bu tarayıcıda veya bu kullanıcı için oynatılamaz.</summary>
    Unavailable = 4,
}

/// <summary>Kararın gerekçesi; yönetici ekranında ve loglarda görünür. Değerler loglarda saklanır; değiştirilmez.</summary>
public enum PlaybackReason
{
    ContainerNotSupported = 1,
    VideoCodecNotSupported = 2,
    AudioCodecNotSupported = 3,
    ImageSubtitleBurnIn = 4,
    BitrateAboveLimit = 5,
    NoVideoStream = 6,
    NotAnalyzed = 7,
    AdaptiveStreamingNotSupported = 8,
    TranscodingNotAllowed = 9,
    TranscodingUnavailable = 10,

    /// <summary>Seçilen ses parçası tarayıcının kendiliğinden çalacağı parça değil (İB 7.6); tarayıcılar parça değiştiremez (P0 §7).</summary>
    AudioTrackNotDefault = 11,
}

/// <summary>Kullanıcı ve sunucu sınırları: kullanıcının dönüştürme izni ve bit hızı sınırı (kbps), FFmpeg kullanılabilir mi.</summary>
public sealed record PlaybackLimits(bool CanTranscode, int? MaxBitrateKbps, bool TranscodingAvailable);

/// <summary>Kararda kullanılan dosya bilgisi.</summary>
/// <param name="Container">FFprobe <c>format_name</c>.</param>
/// <param name="Extension">Dosya uzantısı (<c>.mkv</c>, <c>.webm</c>); MKV ile WebM aynı <c>format_name</c>'i paylaşır.</param>
/// <param name="Bitrate">Toplam bit hızı (bit/sn).</param>
/// <param name="Streams">Akışlar; analiz edilmemiş dosyada boş.</param>
/// <param name="IsAnalyzed">FFprobe sonucu var mı.</param>
public sealed record PlaybackSource(string? Container, string Extension, long? Bitrate, IReadOnlyCollection<MediaStream> Streams, bool IsAnalyzed);

/// <summary>Karar: yöntem, gerekçeler ve seçilen akışlar; <c>TranscodeAudio</c> sesin AAC'ye çevrileceğini söyler.</summary>
public sealed record PlaybackDecision(
    PlaybackMethod Method, IReadOnlyList<PlaybackReason> Reasons, int? VideoStreamIndex, int? AudioStreamIndex, bool TranscodeAudio);

/// <summary>FFprobe codec ve kapsayıcı adlarının istemci profili anahtarlarına eşlenmesi.</summary>
public static class PlaybackCodecs
{
    public static readonly IReadOnlySet<string> ContainerKeys = new HashSet<string>(StringComparer.Ordinal) { "mp4", "webm", "matroska" };

    public static readonly IReadOnlySet<string> VideoKeys = new HashSet<string>(StringComparer.Ordinal)
    {
        "h264", "h264-10", "hevc", "hevc-10", "av1", "av1-10", "vp9", "vp9-10",
    };

    public static readonly IReadOnlySet<string> AudioKeys = new HashSet<string>(StringComparer.Ordinal)
    {
        "aac", "mp3", "ac3", "eac3", "opus", "flac", "vorbis",
    };

    /// <summary>Kapsayıcı anahtarı; tanınmayan kapsayıcı (AVI, MPEG-TS) <see langword="null"/>.</summary>
    public static string? Container(string? formatName, string extension)
    {
        var formats = (formatName ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);
        if (formats.Contains("mp4", StringComparer.Ordinal) || formats.Contains("mov", StringComparer.Ordinal))
        {
            return "mp4";
        }

        if (formats.Contains("matroska", StringComparer.Ordinal) || formats.Contains("webm", StringComparer.Ordinal))
        {
            return string.Equals(extension, ".webm", StringComparison.OrdinalIgnoreCase) ? "webm" : "matroska";
        }

        return null;
    }

    /// <summary>Video anahtarı; 10 bit ve üstü için <c>-10</c> eki. Tanınmayan codec <see langword="null"/>.</summary>
    public static string? Video(MediaStream stream)
    {
        var codec = stream.Codec switch
        {
            "h264" => "h264",
            "hevc" => "hevc",
            "av1" => "av1",
            "vp9" => "vp9",
            _ => null,
        };
        return codec is null ? null : stream.BitDepth is >= 10 ? codec + "-10" : codec;
    }

    /// <summary>Ses anahtarı; tanınmayan codec (DTS, TrueHD, PCM) <see langword="null"/>.</summary>
    public static string? Audio(MediaStream stream) => stream.Codec switch
    {
        "aac" or "mp3" or "ac3" or "eac3" or "opus" or "flac" or "vorbis" => stream.Codec,
        _ => null,
    };
}

/// <summary>
/// Oynatma kararı (Architecture §6.7, saf kod):
/// <list type="number">
/// <item>Kapsayıcı, video ve ses destekleniyor, seçilen ses tarayıcının varsayılan parçası, görüntü tabanlı altyazı seçilmemiş, bit hızı
/// sınırın altında → DirectPlay.</item>
/// <item>Video destekleniyor ama kapsayıcı veya ses desteklenmiyor → DirectStream (ses gerekirse AAC).</item>
/// <item>Diğer durumlar (video codec, bit hızı, görüntü tabanlı altyazı) → Transcode.</item>
/// </list>
/// HLS gerektiren yöntemler tarayıcı uyarlamalı akışı oynatamıyorsa, dönüştürme kullanıcıya kapalıysa veya FFmpeg yoksa
/// <see cref="PlaybackMethod.Unavailable"/> döner. Analiz edilmemiş dosya doğrudan denenir (tarayıcı oynatamazsa oynatıcı hata gösterir).
/// </summary>
public static class PlaybackDecisionService
{
    /// <param name="source">Dosya ve akışları.</param>
    /// <param name="client">Tarayıcı yetenekleri.</param>
    /// <param name="limits">Kullanıcı ve sunucu sınırları.</param>
    /// <param name="audioStreamIndex">Seçilen ses akışı; yoksa varsayılan, o da yoksa ilk ses.</param>
    /// <param name="subtitleStreamIndex">Seçilen gömülü altyazı akışı; yoksa altyazısız.</param>
    public static PlaybackDecision Decide(
        PlaybackSource source, ClientProfile client, PlaybackLimits limits, int? audioStreamIndex = null, int? subtitleStreamIndex = null)
    {
        if (!source.IsAnalyzed)
        {
            return new PlaybackDecision(PlaybackMethod.DirectPlay, [PlaybackReason.NotAnalyzed], null, null, false);
        }

        var video = source.Streams.Where(s => s.Type == MediaStreamType.Video && !s.IsAttachedPicture).OrderBy(s => s.StreamIndex).FirstOrDefault();
        var audios = source.Streams.Where(s => s.Type == MediaStreamType.Audio).OrderBy(s => s.StreamIndex).ToList();
        var browserDefault = audios.FirstOrDefault(s => s.IsDefault) ?? audios.FirstOrDefault();
        var audio = audios.FirstOrDefault(s => s.StreamIndex == audioStreamIndex) ?? audios.FirstOrDefault(s => s.IsDefault) ?? audios.FirstOrDefault();
        var trackOk = audio == browserDefault;
        var subtitle = source.Streams.FirstOrDefault(s => s.Type == MediaStreamType.Subtitle && s.StreamIndex == subtitleStreamIndex);

        var containerOk = PlaybackCodecs.Container(source.Container, source.Extension) is { } container && client.Containers.Contains(container);
        var videoOk = video is not null && PlaybackCodecs.Video(video) is { } videoKey && client.VideoCodecs.Contains(videoKey);
        var audioOk = audio is null || (PlaybackCodecs.Audio(audio) is { } audioKey && client.AudioCodecs.Contains(audioKey));
        var burnIn = subtitle is { IsImageSubtitle: true };
        var overLimit = limits.MaxBitrateKbps is { } limit && source.Bitrate is { } bitrate && bitrate > limit * 1000L;

        var reasons = new List<PlaybackReason>();
        Add(reasons, video is null, PlaybackReason.NoVideoStream);
        Add(reasons, !containerOk, PlaybackReason.ContainerNotSupported);
        Add(reasons, video is not null && !videoOk, PlaybackReason.VideoCodecNotSupported);
        Add(reasons, !audioOk, PlaybackReason.AudioCodecNotSupported);
        Add(reasons, burnIn, PlaybackReason.ImageSubtitleBurnIn);
        Add(reasons, overLimit, PlaybackReason.BitrateAboveLimit);
        Add(reasons, !trackOk, PlaybackReason.AudioTrackNotDefault);

        if (video is null)
        {
            // Yalnızca ses veya bozuk dosya: tarayıcı oynatabiliyorsa doğrudan, değilse oynatılamaz (v1'de ses dönüştürme yok).
            return new PlaybackDecision(containerOk && audioOk ? PlaybackMethod.DirectPlay : PlaybackMethod.Unavailable, reasons, null, audio?.StreamIndex, false);
        }

        var method = (containerOk && trackOk, videoOk, audioOk, burnIn, overLimit) switch
        {
            (true, true, true, false, false) => PlaybackMethod.DirectPlay,
            (_, true, _, false, false) => PlaybackMethod.DirectStream,
            _ => PlaybackMethod.Transcode,
        };

        if (method != PlaybackMethod.DirectPlay)
        {
            Add(reasons, !client.AdaptiveStreaming, PlaybackReason.AdaptiveStreamingNotSupported);
            Add(reasons, !limits.TranscodingAvailable, PlaybackReason.TranscodingUnavailable);
            Add(reasons, method == PlaybackMethod.Transcode && !limits.CanTranscode, PlaybackReason.TranscodingNotAllowed);
            if (!client.AdaptiveStreaming || !limits.TranscodingAvailable || (method == PlaybackMethod.Transcode && !limits.CanTranscode))
            {
                method = PlaybackMethod.Unavailable;
            }
        }

        return new PlaybackDecision(method, reasons, video.StreamIndex, audio?.StreamIndex, method != PlaybackMethod.DirectPlay && !audioOk);
    }

    private static void Add(List<PlaybackReason> reasons, bool condition, PlaybackReason reason)
    {
        if (condition)
        {
            reasons.Add(reason);
        }
    }
}
