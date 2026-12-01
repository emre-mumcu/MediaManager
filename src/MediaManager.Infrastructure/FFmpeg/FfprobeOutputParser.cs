using System.Globalization;
using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Domain.Media;

namespace MediaManager.Infrastructure.FFmpeg;

/// <summary><c>ffprobe -print_format json -show_format -show_streams -show_chapters</c> çıktısını çözümler.</summary>
internal static class FfprobeOutputParser
{
    /// <summary>Görüntü tabanlı altyazı codec'leri: tarayıcıda yalnızca videoya gömülerek gösterilebilir (P0 §7).</summary>
    private static readonly HashSet<string> ImageSubtitleCodecs = new(StringComparer.OrdinalIgnoreCase)
    {
        "hdmv_pgs_subtitle", "dvd_subtitle", "dvb_subtitle", "xsub",
    };

    public static ProbeResult Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var streams = root.TryGetProperty("streams", out var streamArray)
            ? streamArray.EnumerateArray().Select(ParseStream).OfType<MediaStream>().ToList()
            : [];

        string? container = null;
        TimeSpan? duration = null;
        long? bitrate = null;
        EmbeddedMetadata? tags = null;
        if (root.TryGetProperty("format", out var format))
        {
            container = String(format, "format_name");
            duration = Double(format, "duration") is { } seconds ? TimeSpan.FromSeconds(seconds) : null;
            bitrate = Long(format, "bit_rate");
            tags = Tags(format);
        }

        var chapters = root.TryGetProperty("chapters", out var chapterArray) && chapterArray.ValueKind == JsonValueKind.Array
            ? chapterArray.EnumerateArray()
                .Select(chapter => Double(chapter, "start_time") is { } start && start >= 0
                    ? new Chapter(TimeSpan.FromSeconds(start), chapter.TryGetProperty("tags", out var chapterTags) ? String(chapterTags, "title") : null)
                    : null)
                .OfType<Chapter>()
                .ToList()
            : [];

        return new ProbeResult(null, container, duration, bitrate, streams, tags, chapters.Count == 0 ? null : chapters);
    }

    /// <summary>
    /// Kapsayıcının metadata etiketleri (P0 §6 kaynak 3). Etiket adları kapsayıcıya göre büyük/küçük harf değişir (MKV <c>TITLE</c>,
    /// MP4 <c>title</c>); açıklama <c>description</c>, <c>synopsis</c> veya <c>comment</c> olabilir. Yıl <c>date</c> veya <c>year</c>
    /// etiketinin ilk dört hanesidir.
    /// </summary>
    private static EmbeddedMetadata? Tags(JsonElement format)
    {
        if (!format.TryGetProperty("tags", out var tags) || tags.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var values = tags.EnumerateObject()
            .Where(property => property.Value.ValueKind == JsonValueKind.String)
            .GroupBy(property => property.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Value.GetString(), StringComparer.OrdinalIgnoreCase);
        string? Get(params string[] names) => names.Select(name => values.GetValueOrDefault(name)).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

        var date = Get("date", "year", "date_released", "creation_date");
        int? year = date is { Length: >= 4 } && int.TryParse(date.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        var metadata = new EmbeddedMetadata(Get("title"), year, Get("genre"), Get("description", "synopsis", "comment"));
        return metadata is { Title: null, Year: null, Genres: null, Overview: null } ? null : metadata;
    }

    private static MediaStream? ParseStream(JsonElement stream)
    {
        var type = String(stream, "codec_type") switch
        {
            "video" => MediaStreamType.Video,
            "audio" => MediaStreamType.Audio,
            "subtitle" => MediaStreamType.Subtitle,
            "attachment" => MediaStreamType.Attachment,
            _ => (MediaStreamType?)null,
        };
        if (type is null || !stream.TryGetProperty("index", out var indexElement))
        {
            return null;
        }

        var codec = String(stream, "codec_name") ?? "unknown";
        var disposition = stream.TryGetProperty("disposition", out var d) ? d : default;
        var tags = stream.TryGetProperty("tags", out var t) ? t : default;

        return new MediaStream(indexElement.GetInt32(), type.Value, codec)
        {
            Profile = String(stream, "profile"),
            Language = tags.ValueKind == JsonValueKind.Object ? String(tags, "language") : null,
            Title = tags.ValueKind == JsonValueKind.Object ? String(tags, "title") : null,
            IsDefault = Flag(disposition, "default"),
            IsForced = Flag(disposition, "forced"),
            IsAttachedPicture = Flag(disposition, "attached_pic"),
            Width = Int(stream, "width"),
            Height = Int(stream, "height"),
            FrameRate = type == MediaStreamType.Video ? FrameRate(String(stream, "avg_frame_rate") ?? String(stream, "r_frame_rate")) : null,
            BitDepth = type == MediaStreamType.Video ? BitDepth(stream) : null,
            HdrFormat = type == MediaStreamType.Video ? Hdr(stream) : HdrFormat.None,
            Channels = Int(stream, "channels"),
            ChannelLayout = String(stream, "channel_layout"),
            Bitrate = Long(stream, "bit_rate"),
            IsImageSubtitle = type == MediaStreamType.Subtitle && ImageSubtitleCodecs.Contains(codec),
        };
    }

    private static HdrFormat Hdr(JsonElement stream)
    {
        if (stream.TryGetProperty("side_data_list", out var sideData)
            && sideData.EnumerateArray().Any(item => String(item, "side_data_type")?.Contains("DOVI", StringComparison.OrdinalIgnoreCase) == true))
        {
            return HdrFormat.DolbyVision;
        }

        return String(stream, "color_transfer") switch
        {
            "smpte2084" => HdrFormat.Hdr10,
            "arib-std-b67" => HdrFormat.Hlg,
            _ => HdrFormat.None,
        };
    }

    private static int? BitDepth(JsonElement stream)
    {
        if (Int(stream, "bits_per_raw_sample") is { } bits and > 0)
        {
            return bits;
        }

        var pixelFormat = String(stream, "pix_fmt");
        if (pixelFormat is null)
        {
            return null;
        }

        return pixelFormat.Contains("12", StringComparison.Ordinal) ? 12
            : pixelFormat.Contains("10", StringComparison.Ordinal) ? 10
            : 8;
    }

    /// <summary>"24000/1001" → 23.976.</summary>
    private static double? FrameRate(string? value)
    {
        var parts = value?.Split('/');
        if (parts is not { Length: 2 }
            || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var numerator)
            || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var denominator)
            || denominator == 0 || numerator == 0)
        {
            return null;
        }

        return Math.Round(numerator / denominator, 3);
    }

    private static string? String(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int? Int(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.Number when value.TryGetInt32(out var number) => number,
                JsonValueKind.String when int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed,
                _ => null,
            }
            : null;

    private static long? Long(JsonElement element, string name) =>
        String(element, name) is { } text && long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    private static double? Double(JsonElement element, string name) =>
        String(element, name) is { } text && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    private static bool Flag(JsonElement disposition, string name) => Int(disposition, name) == 1;
}
