namespace MediaManager.Domain.Media;

/// <summary>Akış türü. Değerler veritabanında saklandığı için değiştirilmez.</summary>
public enum MediaStreamType
{
    Video = 1,
    Audio = 2,
    Subtitle = 3,
    Attachment = 4,
}

/// <summary>HDR biçimi. Değerler veritabanında saklandığı için değiştirilmez.</summary>
public enum HdrFormat
{
    None = 0,
    Hdr10 = 1,
    Hlg = 2,
    DolbyVision = 3,
}

/// <summary>Bir dosyadaki video, ses, altyazı veya ek akışı (FFprobe sonucu, Database-Design §3.3).</summary>
public sealed class MediaStream
{
    private MediaStream()
    {
        Codec = string.Empty;
    }

    public MediaStream(int streamIndex, MediaStreamType type, string codec)
    {
        Id = Guid.CreateVersion7();
        StreamIndex = streamIndex;
        Type = type;
        Codec = codec;
    }

    public Guid Id { get; private set; }

    public Guid MediaFileId { get; private set; }

    /// <summary>FFprobe akış indeksi.</summary>
    public int StreamIndex { get; private set; }

    public MediaStreamType Type { get; private set; }

    public string Codec { get; private set; }

    public string? Profile { get; init; }

    /// <summary>ISO 639-2 dil kodu (ör. <c>tur</c>, <c>eng</c>).</summary>
    public string? Language { get; init; }

    public string? Title { get; init; }

    public bool IsDefault { get; init; }

    public bool IsForced { get; init; }

    public int? Width { get; init; }

    public int? Height { get; init; }

    public double? FrameRate { get; init; }

    public int? BitDepth { get; init; }

    public HdrFormat HdrFormat { get; init; }

    public int? Channels { get; init; }

    public string? ChannelLayout { get; init; }

    public long? Bitrate { get; init; }

    /// <summary>PGS/VobSub gibi görüntü tabanlı altyazı: yalnızca videoya gömülerek gösterilebilir.</summary>
    public bool IsImageSubtitle { get; init; }

    /// <summary>Gömülü kapak görseli (attached_pic).</summary>
    public bool IsAttachedPicture { get; init; }
}
