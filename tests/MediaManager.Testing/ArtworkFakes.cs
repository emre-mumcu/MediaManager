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

    public ConcurrentQueue<(string Path, int StreamIndex, TimeSpan Time)> Requests { get; } = new();

    public ConcurrentBag<FakeVideoFrame> Frames { get; } = [];

    /// <param name="time">İstenen kare zamanı.</param>
    /// <param name="statistics"><c>null</c> ise o zamanda kare çıkarılamaz.</param>
    public FakeVideoFrameSource At(TimeSpan time, FrameStatistics? statistics)
    {
        _statistics[time] = statistics;
        return this;
    }

    public Task<IVideoFrame?> CaptureAsync(string videoPath, int videoStreamIndex, TimeSpan time, CancellationToken cancellationToken)
    {
        Requests.Enqueue((videoPath, videoStreamIndex, time));
        var statistics = _statistics.TryGetValue(time, out var configured) ? configured : Usable;
        if (statistics is null)
        {
            return Task.FromResult<IVideoFrame?>(null);
        }

        var frame = new FakeVideoFrame(time, statistics);
        Frames.Add(frame);
        return Task.FromResult<IVideoFrame?>(frame);
    }
}

/// <summary>Dosya yazmadan, çağrıları kaydeden görsel üretici.</summary>
public sealed class FakeArtworkRenderer : IArtworkRenderer
{
    public ConcurrentBag<(Guid ItemId, TimeSpan FrameTime)> Rendered { get; } = [];

    public Task<IReadOnlyList<RenderedArtwork>> RenderFromFrameAsync(IVideoFrame frame, Guid mediaItemId, CancellationToken cancellationToken)
    {
        Rendered.Add((mediaItemId, frame.Time));
        var directory = $@"artwork\{mediaItemId:N}";
        return Task.FromResult<IReadOnlyList<RenderedArtwork>>(
        [
            new RenderedArtwork(ArtworkType.Poster, directory + @"\poster.webp", 600, 900),
            new RenderedArtwork(ArtworkType.Backdrop, directory + @"\backdrop.webp", 1920, 1080),
            new RenderedArtwork(ArtworkType.Thumb, directory + @"\thumb.webp", 400, 225),
        ]);
    }
}
