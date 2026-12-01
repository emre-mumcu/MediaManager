using MediaManager.Domain.Media;
using MediaManager.Infrastructure.FFmpeg;

namespace MediaManager.Infrastructure.Tests.FFmpeg;

public sealed class FfprobeOutputParserTests
{
    private const string Sample = """
        {
          "streams": [
            { "index": 0, "codec_name": "hevc", "codec_type": "video", "profile": "Main 10", "width": 3840, "height": 2160,
              "pix_fmt": "yuv420p10le", "color_transfer": "smpte2084", "avg_frame_rate": "24000/1001",
              "disposition": { "default": 1, "forced": 0, "attached_pic": 0 } },
            { "index": 1, "codec_name": "eac3", "codec_type": "audio", "channels": 6, "channel_layout": "5.1(side)", "bit_rate": "640000",
              "disposition": { "default": 1 }, "tags": { "language": "tur", "title": "Türkçe 5.1" } },
            { "index": 2, "codec_name": "aac", "codec_type": "audio", "channels": 2, "disposition": { "default": 0 }, "tags": { "language": "eng" } },
            { "index": 3, "codec_name": "hdmv_pgs_subtitle", "codec_type": "subtitle", "disposition": { "forced": 1 }, "tags": { "language": "tur" } },
            { "index": 4, "codec_name": "subrip", "codec_type": "subtitle", "tags": { "language": "eng" } },
            { "index": 5, "codec_name": "mjpeg", "codec_type": "video", "width": 600, "height": 900, "disposition": { "attached_pic": 1 } },
            { "index": 6, "codec_name": "bin_data", "codec_type": "data" }
          ],
          "format": { "format_name": "matroska,webm", "duration": "6480.123000", "bit_rate": "25000000" }
        }
        """;

    /// <summary>İB 6.5a: kapsayıcı etiketleri (MKV büyük harf, MP4 küçük harf); yıl tarihten.</summary>
    [Theory]
    [InlineData("""{ "TITLE": "Başlık", "DATE": "2010-05-03", "GENRE": "Dram", "DESCRIPTION": "Açıklama" }""", "Başlık", 2010, "Dram", "Açıklama")]
    [InlineData("""{ "title": "Başlık", "date": "1999", "synopsis": "Özet" }""", "Başlık", 1999, null, "Özet")]
    [InlineData("""{ "comment": "Yorum", "encoder": "Lavf" }""", null, null, null, "Yorum")]
    public void Container_tags_are_read(string tags, string? title, int? year, string? genre, string? overview)
    {
        var result = FfprobeOutputParser.Parse($$"""{ "streams": [], "format": { "format_name": "matroska,webm", "tags": {{tags}} } }""");

        Assert.Equal(new EmbeddedMetadata(title, year, genre, overview), result.Tags);
    }

    [Fact]
    public void Chapters_are_parsed_with_titles_and_bad_entries_are_skipped()
    {
        var result = FfprobeOutputParser.Parse("""
            { "streams": [], "chapters": [
                { "id": 0, "start_time": "0.000000", "tags": { "title": "Açılış" } },
                { "id": 1, "start_time": "312.5" },
                { "id": 2, "start_time": "-1" },
                { "id": 3 } ] }
            """);

        Assert.Equal([(TimeSpan.Zero, "Açılış"), (TimeSpan.FromSeconds(312.5), null)], result.Chapters!.Select(c => (c.Start, c.Title)));
        Assert.Null(FfprobeOutputParser.Parse("""{ "streams": [], "chapters": [] }""").Chapters);
    }

    [Fact]
    public void Missing_or_irrelevant_container_tags_give_no_metadata() =>
        Assert.Null(FfprobeOutputParser.Parse("""{ "streams": [], "format": { "tags": { "encoder": "Lavf" } } }""").Tags);

    [Fact]
    public void Format_fields_are_parsed_with_invariant_culture()
    {
        var result = FfprobeOutputParser.Parse(Sample);

        Assert.True(result.Succeeded);
        Assert.Equal("matroska,webm", result.Container);
        Assert.Equal(TimeSpan.FromSeconds(6480.123), result.Duration);
        Assert.Equal(25_000_000, result.Bitrate);
    }

    [Fact]
    public void Video_stream_details_include_hdr_bit_depth_and_frame_rate()
    {
        var video = FfprobeOutputParser.Parse(Sample).Streams.Single(s => s.StreamIndex == 0);

        Assert.Equal((MediaStreamType.Video, "hevc", "Main 10"), (video.Type, video.Codec, video.Profile));
        Assert.Equal((3840, 2160), (video.Width, video.Height));
        Assert.Equal(10, video.BitDepth);
        Assert.Equal(HdrFormat.Hdr10, video.HdrFormat);
        Assert.Equal(23.976, video.FrameRate);
        Assert.True(video.IsDefault);
    }

    [Fact]
    public void Audio_and_subtitle_streams_keep_language_and_flags()
    {
        var streams = FfprobeOutputParser.Parse(Sample).Streams;

        var turkishAudio = streams.Single(s => s.StreamIndex == 1);
        Assert.Equal(("tur", "Türkçe 5.1", 6, "5.1(side)", 640_000L), (turkishAudio.Language, turkishAudio.Title, turkishAudio.Channels, turkishAudio.ChannelLayout, turkishAudio.Bitrate));

        var pgs = streams.Single(s => s.StreamIndex == 3);
        Assert.True(pgs.IsImageSubtitle);
        Assert.True(pgs.IsForced);

        Assert.False(streams.Single(s => s.StreamIndex == 4).IsImageSubtitle);
        Assert.True(streams.Single(s => s.StreamIndex == 5).IsAttachedPicture);
    }

    [Fact]
    public void Unknown_stream_types_are_ignored() =>
        Assert.DoesNotContain(FfprobeOutputParser.Parse(Sample).Streams, s => s.StreamIndex == 6);

    [Theory]
    [InlineData("arib-std-b67", HdrFormat.Hlg)]
    [InlineData("bt709", HdrFormat.None)]
    public void Transfer_characteristics_map_to_hdr_format(string transfer, HdrFormat expected)
    {
        var json = $$"""{ "streams": [ { "index": 0, "codec_type": "video", "codec_name": "hevc", "color_transfer": "{{transfer}}" } ] }""";

        Assert.Equal(expected, FfprobeOutputParser.Parse(json).Streams.Single().HdrFormat);
    }

    [Fact]
    public void Dolby_vision_side_data_wins_over_transfer()
    {
        const string json = """
            { "streams": [ { "index": 0, "codec_type": "video", "codec_name": "hevc", "color_transfer": "smpte2084",
              "side_data_list": [ { "side_data_type": "DOVI configuration record" } ] } ] }
            """;

        Assert.Equal(HdrFormat.DolbyVision, FfprobeOutputParser.Parse(json).Streams.Single().HdrFormat);
    }

    [Fact]
    public void Missing_format_and_odd_frame_rates_do_not_throw()
    {
        const string json = """{ "streams": [ { "index": 0, "codec_type": "video", "codec_name": "h264", "avg_frame_rate": "0/0", "pix_fmt": "yuv420p" } ] }""";

        var result = FfprobeOutputParser.Parse(json);

        Assert.Null(result.Duration);
        Assert.Null(result.Streams.Single().FrameRate);
        Assert.Equal(8, result.Streams.Single().BitDepth);
    }
}
