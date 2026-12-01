using System.Collections.Concurrent;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Artworks;
using MediaManager.Domain.Artworks;

namespace MediaManager.Testing;

/// <summary>Dosyası olmayan sahte kare.</summary>
public sealed class FakeVideoFrame(TimeSpan time, FrameStatistics statistics) : IVideoFrame
{
    public TimeSpan Time { get; } = time;

    public FrameStatistics Statistics { get; } = statistics;

    public bool Disposed { get; private set; }

    public void Dispose() => Disposed = true;
}

/// <summary>Zamana göre önceden tanımlanmış istatistiklerle kare döndürür; tanımsız zamanlar kullanılabilir karedir.</summary>
public sealed class FakeVideoFrameSource : IVideoFrameSource
{
    private static readonly FrameStatistics Usable = new(110, 40);

    private readonly ConcurrentDictionary<TimeSpan, FrameStatistics?> _statistics = new();

    public ConcurrentQueue<(string Path, int StreamIndex, TimeSpan Time, Domain.Media.HdrFormat Hdr)> Requests { get; } = new();

    /// <summary>Gömülü kapak istekleri (video yolu, akış).</summary>
    public ConcurrentQueue<(string Path, int StreamIndex)> CoverRequests { get; } = new();

    public ConcurrentBag<FakeVideoFrame> Frames { get; } = [];

    /// <summary>Gömülü kapak çıkarılamasın (bozuk kapak).</summary>
    public bool FailCovers { get; set; }

    /// <param name="time">İstenen kare zamanı.</param>
    /// <param name="statistics"><c>null</c> ise o zamanda kare çıkarılamaz.</param>
    public FakeVideoFrameSource At(TimeSpan time, FrameStatistics? statistics)
    {
        _statistics[time] = statistics;
        return this;
    }

    public Task<IVideoFrame?> CaptureAsync(string videoPath, int videoStreamIndex, TimeSpan time, Domain.Media.HdrFormat hdr, CancellationToken cancellationToken)
    {
        Requests.Enqueue((videoPath, videoStreamIndex, time, hdr));
        var statistics = _statistics.TryGetValue(time, out var configured) ? configured : Usable;
        if (statistics is null)
        {
            return Task.FromResult<IVideoFrame?>(null);
        }

        var frame = new FakeVideoFrame(time, statistics);
        Frames.Add(frame);
        return Task.FromResult<IVideoFrame?>(frame);
    }

    public Task<IVideoFrame?> ExtractAttachedPictureAsync(string videoPath, int streamIndex, CancellationToken cancellationToken)
    {
        CoverRequests.Enqueue((videoPath, streamIndex));
        return Task.FromResult<IVideoFrame?>(FailCovers ? null : new FakeVideoFrame(TimeSpan.Zero, Usable));
    }
}

/// <summary>Dosya yazmadan, çağrıları kaydeden görsel üretici.</summary>
public sealed class FakeArtworkRenderer : IArtworkRenderer
{
    private readonly ConcurrentDictionary<string, bool> _unreadable = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Kareden üretimler (öğe, kare zamanı, türler).</summary>
    public ConcurrentBag<(Guid ItemId, TimeSpan FrameTime, IReadOnlyCollection<ArtworkType> Types)> Rendered { get; } = [];

    /// <summary>Yerel dosyadan üretimler (öğe, tam yol, türler).</summary>
    public ConcurrentBag<(Guid ItemId, string Path, IReadOnlyCollection<ArtworkType> Types)> RenderedFiles { get; } = [];

    /// <summary>Bu tam yoldaki görsel okunamaz (bozuk veya çok büyük).</summary>
    public FakeArtworkRenderer Unreadable(string fullPath)
    {
        _unreadable[fullPath] = true;
        return this;
    }

    public Task<IReadOnlyList<RenderedArtwork>> RenderAsync(IVideoFrame frame, Guid mediaItemId, IReadOnlyCollection<ArtworkType> types, CancellationToken cancellationToken)
    {
        Rendered.Add((mediaItemId, frame.Time, types));
        return Task.FromResult(Files(mediaItemId, types));
    }

    public Task<IReadOnlyList<RenderedArtwork>?> RenderFromFileAsync(string imagePath, Guid mediaItemId, IReadOnlyCollection<ArtworkType> types, CancellationToken cancellationToken)
    {
        if (_unreadable.ContainsKey(imagePath))
        {
            return Task.FromResult<IReadOnlyList<RenderedArtwork>?>(null);
        }

        RenderedFiles.Add((mediaItemId, imagePath, types));
        return Task.FromResult<IReadOnlyList<RenderedArtwork>?>(Files(mediaItemId, types));
    }

    /// <summary>Yüklemeler (öğe, tür); içeriği "bozuk" ile başlayan dosyalar görsel değil sayılır.</summary>
    public ConcurrentBag<(Guid ItemId, ArtworkType Type)> Uploads { get; } = [];

    public Task<byte[]> RenderPreviewAsync(IVideoFrame frame, int maxWidth, CancellationToken cancellationToken) =>
        Task.FromResult<byte[]>([1, 2, 3]);

    public Task<string?> SaveUploadAsync(string sourcePath, Guid mediaItemId, ArtworkType type, CancellationToken cancellationToken)
    {
        if (File.ReadAllText(sourcePath).StartsWith("bozuk", StringComparison.Ordinal))
        {
            return Task.FromResult<string?>(null);
        }

        Uploads.Add((mediaItemId, type));
        return Task.FromResult<string?>(Path.Combine(@"C:\Uploads\artwork", $"{mediaItemId:N}.webp"));
    }

    private static IReadOnlyList<RenderedArtwork> Files(Guid mediaItemId, IReadOnlyCollection<ArtworkType> types)
    {
        var directory = $@"artwork\{mediaItemId:N}";
        return types.Select(type => type switch
        {
            ArtworkType.Poster => new RenderedArtwork(type, directory + @"\poster.webp", 600, 900),
            ArtworkType.Backdrop => new RenderedArtwork(type, directory + @"\backdrop.webp", 1920, 1080),
            _ => new RenderedArtwork(type, directory + @"\thumb.webp", 400, 225),
        }).ToList();
    }
}
