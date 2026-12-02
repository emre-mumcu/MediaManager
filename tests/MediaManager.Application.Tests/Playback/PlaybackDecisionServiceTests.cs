using MediaManager.Application.Playback;
using MediaManager.Domain.Media;

namespace MediaManager.Application.Tests.Playback;

/// <summary>Oynatma karar matrisi (İB 7.2, Architecture §6.7).</summary>
public sealed class PlaybackDecisionServiceTests
{
    /// <summary>Chrome/Edge benzeri: MP4 ve WebM; H.264, VP9, AV1 (8 bit); AAC, MP3, Opus, FLAC, Vorbis; MKV, HEVC ve AC-3 yok.</summary>
    private static readonly ClientProfile Chrome = ClientProfile.From(
        ["mp4", "webm"], ["h264", "vp9", "av1"], ["aac", "mp3", "opus", "flac", "vorbis"], adaptiveStreaming: true);

    private static readonly PlaybackLimits Open = new(CanTranscode: true, MaxBitrateKbps: null, TranscodingAvailable: true);

    [Fact]
    public void Mp4_h264_aac_plays_directly() =>
        AssertDecision(Decide(File("mov,mp4,m4a,3gp,3g2,mj2", ".mp4", Video("h264"), Audio(1, "aac"))), PlaybackMethod.DirectPlay, []);

    [Fact]
    public void Webm_vp9_opus_plays_directly() =>
        AssertDecision(Decide(File("matroska,webm", ".webm", Video("vp9"), Audio(1, "opus"))), PlaybackMethod.DirectPlay, []);

    [Fact]
    public void Mkv_h264_ac3_is_remuxed_and_audio_converted()
    {
        var decision = Decide(File("matroska,webm", ".mkv", Video("h264"), Audio(1, "ac3")));

        AssertDecision(decision, PlaybackMethod.DirectStream, [PlaybackReason.ContainerNotSupported, PlaybackReason.AudioCodecNotSupported]);
        Assert.True(decision.TranscodeAudio);
    }

    [Fact]
    public void Mkv_h264_aac_is_remuxed_without_audio_conversion()
    {
        var decision = Decide(File("matroska,webm", ".mkv", Video("h264"), Audio(1, "aac")));

        AssertDecision(decision, PlaybackMethod.DirectStream, [PlaybackReason.ContainerNotSupported]);
        Assert.False(decision.TranscodeAudio);
    }

    [Fact]
    public void Hevc_10_bit_and_10_bit_h264_are_transcoded()
    {
        AssertDecision(Decide(File("matroska,webm", ".mkv", Video("hevc", 10), Audio(1, "eac3"))), PlaybackMethod.Transcode,
            [PlaybackReason.ContainerNotSupported, PlaybackReason.VideoCodecNotSupported, PlaybackReason.AudioCodecNotSupported]);
        AssertDecision(Decide(File("mov,mp4", ".mp4", Video("h264", 10), Audio(1, "aac"))), PlaybackMethod.Transcode, [PlaybackReason.VideoCodecNotSupported]);
    }

    [Fact]
    public void Image_subtitle_is_burned_in_and_text_subtitle_is_not()
    {
        var file = File("mov,mp4", ".mp4", Video("h264"), Audio(1, "aac"),
            new MediaStream(2, MediaStreamType.Subtitle, "hdmv_pgs_subtitle") { IsImageSubtitle = true },
            new MediaStream(3, MediaStreamType.Subtitle, "mov_text"));

        AssertDecision(Decide(file, subtitle: 2), PlaybackMethod.Transcode, [PlaybackReason.ImageSubtitleBurnIn]);
        AssertDecision(Decide(file, subtitle: 3), PlaybackMethod.DirectPlay, []);
    }

    [Fact]
    public void Bitrate_above_the_user_limit_is_transcoded()
    {
        var file = File("mov,mp4", ".mp4", Video("h264"), Audio(1, "aac")) with { Bitrate = 12_000_000 };

        AssertDecision(Decide(file, limits: Open with { MaxBitrateKbps = 8_000 }), PlaybackMethod.Transcode, [PlaybackReason.BitrateAboveLimit]);
        AssertDecision(Decide(file, limits: Open with { MaxBitrateKbps = 20_000 }), PlaybackMethod.DirectPlay, []);
    }

    [Fact]
    public void Selected_audio_track_decides_and_default_track_is_used_otherwise()
    {
        var file = File("mov,mp4", ".mp4", Video("h264"), Audio(1, "aac"), Audio(2, "ac3", isDefault: true));

        var byDefault = Decide(file);
        Assert.Equal((PlaybackMethod.DirectStream, 2), (byDefault.Method, byDefault.AudioStreamIndex));
        // Tarayıcı varsayılan parçayı (2) çalar; başka parça ancak kapsayıcı değişimiyle (İB 7.6).
        var chosen = Decide(file, audio: 1);
        AssertDecision(chosen, PlaybackMethod.DirectStream, [PlaybackReason.AudioTrackNotDefault]);
        Assert.Equal((1, false), (chosen.AudioStreamIndex, chosen.TranscodeAudio));

        var aacDefault = File("mov,mp4", ".mp4", Video("h264"), Audio(1, "aac", isDefault: true), Audio(2, "aac"));
        AssertDecision(Decide(aacDefault, audio: 1), PlaybackMethod.DirectPlay, []);
        AssertDecision(Decide(aacDefault, audio: 2), PlaybackMethod.DirectStream, [PlaybackReason.AudioTrackNotDefault]);
    }

    [Fact]
    public void Limits_make_conversion_unavailable_with_reasons()
    {
        var hevc = File("matroska,webm", ".mkv", Video("hevc"), Audio(1, "aac"));
        var mkv = File("matroska,webm", ".mkv", Video("h264"), Audio(1, "aac"));

        AssertDecision(Decide(hevc, limits: Open with { CanTranscode = false }), PlaybackMethod.Unavailable,
            [PlaybackReason.ContainerNotSupported, PlaybackReason.VideoCodecNotSupported, PlaybackReason.TranscodingNotAllowed]);
        AssertDecision(Decide(mkv, limits: Open with { CanTranscode = false }), PlaybackMethod.DirectStream, [PlaybackReason.ContainerNotSupported]);
        AssertDecision(Decide(mkv, limits: Open with { TranscodingAvailable = false }), PlaybackMethod.Unavailable,
            [PlaybackReason.ContainerNotSupported, PlaybackReason.TranscodingUnavailable]);
        AssertDecision(Decide(mkv, client: Chrome with { AdaptiveStreaming = false }), PlaybackMethod.Unavailable,
            [PlaybackReason.ContainerNotSupported, PlaybackReason.AdaptiveStreamingNotSupported]);
    }

    [Fact]
    public void Unanalyzed_files_are_tried_directly_and_cover_art_is_not_the_video()
    {
        AssertDecision(PlaybackDecisionService.Decide(new PlaybackSource(null, ".avi", null, [], IsAnalyzed: false), Chrome, Open),
            PlaybackMethod.DirectPlay, [PlaybackReason.NotAnalyzed]);

        var withCover = File("mov,mp4", ".mp4", new MediaStream(0, MediaStreamType.Video, "mjpeg") { IsAttachedPicture = true }, Video("h264", index: 1), Audio(2, "aac"));
        var decision = Decide(withCover);
        Assert.Equal((PlaybackMethod.DirectPlay, 1), (decision.Method, decision.VideoStreamIndex));
    }

    [Fact]
    public void Audio_only_files_play_directly_or_not_at_all()
    {
        AssertDecision(Decide(File("mov,mp4", ".m4a", Audio(0, "aac"))), PlaybackMethod.DirectPlay, [PlaybackReason.NoVideoStream]);
        AssertDecision(Decide(File("matroska,webm", ".mka", Audio(0, "dts"))), PlaybackMethod.Unavailable,
            [PlaybackReason.NoVideoStream, PlaybackReason.ContainerNotSupported, PlaybackReason.AudioCodecNotSupported]);
    }

    [Fact]
    public void Client_profile_keeps_only_known_keys()
    {
        var profile = ClientProfile.From([" MP4 ", "avi", "webm"], ["H264", "hevc-10", "xvid"], Enumerable.Repeat("aac", 100).Append("opus"), true);

        Assert.Equal(["mp4", "webm"], profile.Containers.Order(StringComparer.Ordinal));
        Assert.Equal(["h264", "hevc-10"], profile.VideoCodecs.Order(StringComparer.Ordinal));
        Assert.Equal(["aac"], profile.AudioCodecs);
        Assert.Equal(["mp4"], ClientProfile.From(["mp4"], null, null, false).Containers);
    }

    private static PlaybackDecision Decide(
        PlaybackSource source, ClientProfile? client = null, PlaybackLimits? limits = null, int? audio = null, int? subtitle = null) =>
        PlaybackDecisionService.Decide(source, client ?? Chrome, limits ?? Open, audio, subtitle);

    private static void AssertDecision(PlaybackDecision decision, PlaybackMethod method, PlaybackReason[] reasons)
    {
        Assert.Equal(method, decision.Method);
        Assert.Equal(reasons, decision.Reasons);
    }

    private static PlaybackSource File(string container, string extension, params MediaStream[] streams) =>
        new(container, extension, 5_000_000, streams, IsAnalyzed: true);

    private static MediaStream Video(string codec, int bitDepth = 8, int index = 0) =>
        new(index, MediaStreamType.Video, codec) { BitDepth = bitDepth, Width = 1920, Height = 1080 };

    private static MediaStream Audio(int index, string codec, bool isDefault = false) =>
        new(index, MediaStreamType.Audio, codec) { Channels = 2, IsDefault = isDefault };
}
