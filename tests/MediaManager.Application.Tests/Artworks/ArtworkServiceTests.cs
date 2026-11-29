using MediaManager.Application.Artworks;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediaManager.Application.Tests.Artworks;

public sealed class ArtworkServiceTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Film = TimeSpan.FromMinutes(100);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Poster_backdrop_and_thumb_are_created_from_first_usable_frame()
    {
        using var database = await TestDatabase.CreateAsync();
        var itemId = await SeedMovieAsync(database, Film);
        var frames = new FakeVideoFrameSource()
            .At(TimeSpan.FromSeconds(60), new FrameStatistics(3, 1))   // siyah
            .At(TimeSpan.FromSeconds(75), null);                       // çıkarılamadı
        var renderer = new FakeArtworkRenderer();

        var generated = await GenerateAsync(database, frames, renderer);

        Assert.Equal(1, generated);
        Assert.Equal([TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(75), TimeSpan.FromSeconds(90)], frames.Requests.Select(r => r.Time));
        Assert.Equal((itemId, TimeSpan.FromSeconds(90)), Assert.Single(renderer.Rendered));
        Assert.All(frames.Frames, frame => Assert.True(frame.Disposed));

        await using var context = database.CreateContext();
        var artworks = await context.Artworks.Where(a => a.MediaItemId == itemId).ToListAsync(Ct);
        Assert.Equal([ArtworkType.Poster, ArtworkType.Backdrop, ArtworkType.Thumb], artworks.Select(a => a.Type).Order());
        Assert.All(artworks, a => Assert.Equal((ArtworkSource.VideoFrame, TimeSpan.FromSeconds(90).Ticks), (a.Source, a.FrameTimeTicks)));
    }

    [Fact]
    public async Task First_captured_frame_is_used_when_no_candidate_is_usable()
    {
        using var database = await TestDatabase.CreateAsync();
        await SeedMovieAsync(database, Film);
        var frames = new FakeVideoFrameSource();
        foreach (var time in FrameSelectionPolicy.Candidates(Film, 60))
        {
            frames.At(time, new FrameStatistics(2, 0.5));
        }

        var renderer = new FakeArtworkRenderer();
        await GenerateAsync(database, frames, renderer);

        Assert.Equal(TimeSpan.FromSeconds(60), Assert.Single(renderer.Rendered).FrameTime);
        Assert.All(frames.Frames, frame => Assert.True(frame.Disposed));
    }

    [Fact]
    public async Task Video_stream_is_used_not_the_embedded_cover()
    {
        using var database = await TestDatabase.CreateAsync();
        await SeedMovieAsync(database, Film, streams:
        [
            new MediaStream(0, MediaStreamType.Video, "mjpeg") { IsAttachedPicture = true },
            new MediaStream(1, MediaStreamType.Video, "h264"),
        ]);
        var frames = new FakeVideoFrameSource();

        await GenerateAsync(database, frames, new FakeArtworkRenderer());

        Assert.All(frames.Requests, request => Assert.Equal(1, request.StreamIndex));
        Assert.Equal(@"D:\Filmler\A (2001).mkv", frames.Requests.First().Path);
    }

    [Fact]
    public async Task Items_with_poster_audio_only_failed_or_offline_files_are_skipped()
    {
        using var database = await TestDatabase.CreateAsync();
        var withPoster = await SeedMovieAsync(database, Film, title: "Posterli");
        await using (var context = database.CreateContext())
        {
            context.Artworks.Add(Artwork.Create(withPoster, ArtworkType.Poster, ArtworkSource.User, "user.webp", 1, 1, Now));
            await context.SaveChangesAsync(Ct);
        }

        await SeedMovieAsync(database, Film, title: "Sadece ses", streams: [new MediaStream(0, MediaStreamType.Audio, "flac")]);
        await SeedMovieAsync(database, Film, title: "Bozuk", probeError: "moov atom not found");
        await SeedMovieAsync(database, Film, title: "USB", folderStatus: SourceStatus.Offline);
        var frames = new FakeVideoFrameSource();

        var generated = await GenerateAsync(database, frames, new FakeArtworkRenderer());

        Assert.Equal(0, generated);
        Assert.Empty(frames.Requests);
    }

    [Fact]
    public async Task Regenerating_replaces_video_frame_artwork_but_keeps_user_artwork()
    {
        using var database = await TestDatabase.CreateAsync();
        var itemId = await SeedMovieAsync(database, Film);
        await using (var context = database.CreateContext())
        {
            context.Artworks.Add(Artwork.Create(itemId, ArtworkType.Backdrop, ArtworkSource.User, "kullanici.webp", 10, 10, Now));
            await context.SaveChangesAsync(Ct);
        }

        await GenerateAsync(database, new FakeVideoFrameSource(), new FakeArtworkRenderer());

        await using var verify = database.CreateContext();
        var backdrop = await verify.Artworks.SingleAsync(a => a.MediaItemId == itemId && a.Type == ArtworkType.Backdrop, Ct);
        Assert.Equal((ArtworkSource.User, "kullanici.webp", 1), (backdrop.Source, backdrop.CachePath, backdrop.Version));
    }

    private static async Task<int> GenerateAsync(TestDatabase database, FakeVideoFrameSource frames, FakeArtworkRenderer renderer)
    {
        await using var context = database.CreateContext();
        var libraryId = (await context.MediaLibraries.FirstAsync(Ct)).Id;
        var service = new ArtworkService(
            context, frames, renderer, new PassThroughWriteGate(), Options.Create(new ArtworkOptions()),
            new FixedTimeProvider(Now), NullLogger<ArtworkService>.Instance);
        return await service.GenerateMissingAsync(libraryId, new RecordingProgress(), Ct);
    }

    private static async Task<Guid> SeedMovieAsync(
        TestDatabase database,
        TimeSpan duration,
        string title = "A",
        MediaStream[]? streams = null,
        string? probeError = null,
        SourceStatus folderStatus = SourceStatus.Online)
    {
        await using var context = database.CreateContext();
        var library = await context.MediaLibraries.Include(l => l.Folders).FirstOrDefaultAsync(Ct);
        if (library is null)
        {
            library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
            context.MediaLibraries.Add(library);
        }

        var folderPath = folderStatus == SourceStatus.Online ? @"D:\Filmler" : $@"F:\USB{Guid.NewGuid():N}";
        var folder = library.Folders.SingleOrDefault(f => f.Path == folderPath) ?? library.AddFolder(folderPath, Now);
        folder.UpdateStatus(folderStatus, Now);

        var movie = new Movie(library.Id, title, 2001, Now);
        var file = movie.AddFile(folder.Id, $"{title} (2001).mkv", 1000, Now);
        if (probeError is null)
        {
            file.RecordProbe("matroska,webm", duration, null, streams ?? [new MediaStream(0, MediaStreamType.Video, "h264")], Now);
        }
        else
        {
            file.RecordProbeFailure(probeError, Now);
        }

        context.MediaItems.Add(movie);
        await context.SaveChangesAsync(Ct);
        return movie.Id;
    }
}
