using MediaManager.Application.Artworks;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediaManager.Application.Tests.Artworks;

/// <summary>Kapak görseli kaynak önceliği (İB 6.6a): kullanıcı → yerel görsel → gömülü kapak → video karesi.</summary>
public sealed class ArtworkServiceTests
{
    private const string Movies = @"D:\Filmler";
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
        Assert.All(frames.Requests, request => Assert.Equal(HdrFormat.None, request.Hdr));
        var rendered = Assert.Single(renderer.Rendered);
        Assert.Equal((itemId, TimeSpan.FromSeconds(90)), (rendered.ItemId, rendered.FrameTime));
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
    public async Task Embedded_cover_becomes_the_poster_and_hdr_video_frames_are_tone_mapped()
    {
        using var database = await TestDatabase.CreateAsync();
        var itemId = await SeedMovieAsync(database, Film, streams:
        [
            new MediaStream(0, MediaStreamType.Video, "mjpeg") { IsAttachedPicture = true },
            new MediaStream(1, MediaStreamType.Video, "hevc") { HdrFormat = HdrFormat.Hdr10 },
        ]);
        var frames = new FakeVideoFrameSource();

        await GenerateAsync(database, frames, new FakeArtworkRenderer());

        Assert.Equal((@"D:\Filmler\A (2001).mkv", 0), Assert.Single(frames.CoverRequests));
        Assert.All(frames.Requests, request => Assert.Equal((1, HdrFormat.Hdr10), (request.StreamIndex, request.Hdr)));
        await using var context = database.CreateContext();
        var sources = await context.Artworks.Where(a => a.MediaItemId == itemId).ToDictionaryAsync(a => a.Type, a => a.Source, Ct);
        Assert.Equal(
            (ArtworkSource.Embedded, ArtworkSource.VideoFrame, ArtworkSource.VideoFrame),
            (sources[ArtworkType.Poster], sources[ArtworkType.Backdrop], sources[ArtworkType.Thumb]));
    }

    [Fact]
    public async Task User_artwork_is_kept_and_audio_only_failed_or_offline_files_are_skipped()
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
        var renderer = new FakeArtworkRenderer();

        await GenerateAsync(database, new FakeVideoFrameSource(), renderer);

        // Kullanıcı posteri korunur; yalnızca eksik backdrop ve thumb üretilir. Diğerlerinden kare alınamaz.
        var rendered = Assert.Single(renderer.Rendered);
        Assert.Equal(withPoster, rendered.ItemId);
        Assert.Equal([ArtworkType.Backdrop, ArtworkType.Thumb], rendered.Types.Order());
        await using var verify = database.CreateContext();
        Assert.Equal("user.webp", (await verify.Artworks.SingleAsync(a => a.MediaItemId == withPoster && a.Type == ArtworkType.Poster, Ct)).CachePath);
    }

    [Fact]
    public async Task Local_images_win_over_frames_and_changes_or_removal_are_followed()
    {
        using var database = await TestDatabase.CreateAsync();
        var itemId = await SeedMovieAsync(database, Film, folder: "Film (2010)");
        var files = new FakeMediaFileSystem()
            .AddFile(Movies, @"Film (2010)\A (2001).mkv")
            .AddFile(Movies, @"Film (2010)\poster.jpg")
            .AddFile(Movies, @"Film (2010)\A (2001)-poster.jpg")
            .AddFile(Movies, @"Film (2010)\fanart.jpg");
        var renderer = new FakeArtworkRenderer();

        Assert.Equal(1, await GenerateAsync(database, new FakeVideoFrameSource(), renderer, files));
        Assert.Equal(0, await GenerateAsync(database, new FakeVideoFrameSource(), renderer, files));

        // Videoya özel poster genel posterden önce; thumb backdrop görselinden.
        Assert.Empty(renderer.Rendered);
        Assert.Contains(renderer.RenderedFiles, r => r.Path.EndsWith("A (2001)-poster.jpg", StringComparison.Ordinal) && r.Types.SequenceEqual([ArtworkType.Poster]));
        Assert.Contains(renderer.RenderedFiles, r => r.Path.EndsWith("fanart.jpg", StringComparison.Ordinal)
            && r.Types.Order().SequenceEqual([ArtworkType.Backdrop, ArtworkType.Thumb]));

        files.AddFile(Movies, @"Film (2010)\fanart.jpg", modified: Now);
        files.RemoveFile(Movies, @"Film (2010)\A (2001)-poster.jpg");
        await GenerateAsync(database, new FakeVideoFrameSource(), renderer, files);
        await using (var context = database.CreateContext())
        {
            var art = await context.Artworks.Where(a => a.MediaItemId == itemId).ToDictionaryAsync(a => a.Type, Ct);
            Assert.Equal((@"Film (2010)\poster.jpg", 2), (art[ArtworkType.Poster].SourceRelativePath, art[ArtworkType.Poster].Version));
            Assert.Equal((Now, 2), (art[ArtworkType.Backdrop].SourceModifiedAt, art[ArtworkType.Backdrop].Version));
        }

        files.RemoveFile(Movies, @"Film (2010)\poster.jpg").RemoveFile(Movies, @"Film (2010)\fanart.jpg");
        await GenerateAsync(database, new FakeVideoFrameSource(), renderer, files);
        await using var after = database.CreateContext();
        Assert.All(await after.Artworks.Where(a => a.MediaItemId == itemId).ToListAsync(Ct), a => Assert.Equal(ArtworkSource.VideoFrame, a.Source));
    }

    [Fact]
    public async Task Unreadable_local_image_falls_back_to_a_frame()
    {
        using var database = await TestDatabase.CreateAsync();
        await SeedMovieAsync(database, Film, folder: "Film (2010)");
        var files = new FakeMediaFileSystem().AddFile(Movies, @"Film (2010)\A (2001).mkv").AddFile(Movies, @"Film (2010)\poster.jpg");
        var renderer = new FakeArtworkRenderer().Unreadable(@"D:\Filmler\Film (2010)\poster.jpg");

        await GenerateAsync(database, new FakeVideoFrameSource(), renderer, files);

        Assert.Equal([ArtworkType.Poster, ArtworkType.Backdrop, ArtworkType.Thumb], Assert.Single(renderer.Rendered).Types.Order());
    }

    [Fact]
    public async Task Series_and_season_covers_come_from_their_folders_or_the_first_episode()
    {
        using var database = await TestDatabase.CreateAsync();
        var (series, seasonOne, seasonTwo) = await SeedSeriesAsync(database);
        var files = new FakeMediaFileSystem()
            .AddFile(@"D:\Diziler", @"Dizi\folder.jpg")
            .AddFile(@"D:\Diziler", @"Dizi\season02-poster.jpg")
            .AddFile(@"D:\Diziler", @"Dizi\Season 01\Dizi S01E01.mkv")
            .AddFile(@"D:\Diziler", @"Dizi\Season 02\Dizi S02E01.mkv");
        var renderer = new FakeArtworkRenderer();

        await GenerateAsync(database, new FakeVideoFrameSource(), renderer, files);

        await using var context = database.CreateContext();
        var art = await context.Artworks.ToListAsync(Ct);
        ArtworkSource Source(Guid id, ArtworkType type) => art.Single(a => a.MediaItemId == id && a.Type == type).Source;
        Assert.Equal((ArtworkSource.LocalFile, ArtworkSource.VideoFrame), (Source(series, ArtworkType.Poster), Source(series, ArtworkType.Backdrop)));
        Assert.Equal(ArtworkSource.LocalFile, Source(seasonTwo, ArtworkType.Poster));
        Assert.Equal(ArtworkSource.VideoFrame, Source(seasonOne, ArtworkType.Poster));
    }

    private static async Task<int> GenerateAsync(TestDatabase database, FakeVideoFrameSource frames, FakeArtworkRenderer renderer, FakeMediaFileSystem? files = null)
    {
        await using var context = database.CreateContext();
        var libraryId = (await context.MediaLibraries.FirstAsync(Ct)).Id;
        var service = new ArtworkService(
            context, files ?? new FakeMediaFileSystem(), frames, renderer, new PassThroughWriteGate(), Options.Create(new ArtworkOptions()),
            new FixedTimeProvider(Now), NullLogger<ArtworkService>.Instance);
        return await service.RefreshAsync(libraryId, new RecordingProgress(), Ct);
    }

    private static async Task<Guid> SeedMovieAsync(
        TestDatabase database,
        TimeSpan duration,
        string title = "A",
        MediaStream[]? streams = null,
        string? probeError = null,
        SourceStatus folderStatus = SourceStatus.Online,
        string? folder = null)
    {
        await using var context = database.CreateContext();
        var library = await context.MediaLibraries.Include(l => l.Folders).FirstOrDefaultAsync(Ct);
        if (library is null)
        {
            library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
            context.MediaLibraries.Add(library);
        }

        var folderPath = folderStatus == SourceStatus.Online ? Movies : $@"F:\USB{Guid.NewGuid():N}";
        var libraryFolder = library.Folders.SingleOrDefault(f => f.Path == folderPath) ?? library.AddFolder(folderPath, Now);
        libraryFolder.UpdateStatus(folderStatus, Now);

        var movie = new Movie(library.Id, title, 2001, Now);
        var relative = folder is null ? $"{title} (2001).mkv" : $@"{folder}\{title} (2001).mkv";
        var file = movie.AddFile(libraryFolder.Id, relative, 1000, Now);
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

    /// <summary>TV kütüphanesi: "Dizi" (iki sezon, birer analiz edilmiş bölüm).</summary>
    private static async Task<(Guid Series, Guid SeasonOne, Guid SeasonTwo)> SeedSeriesAsync(TestDatabase database)
    {
        await using var context = database.CreateContext();
        var library = MediaLibrary.Create("Diziler", LibraryKind.TvShows, Now);
        var folder = library.AddFolder(@"D:\Diziler", Now);
        folder.UpdateStatus(SourceStatus.Online, Now);
        var series = new Series(library.Id, "Dizi", 2015, Now);
        var one = new Season(library.Id, series.Id, 1, Now);
        var two = new Season(library.Id, series.Id, 2, Now);
        var items = new List<MediaItem> { series, one, two };
        foreach (var season in new[] { one, two })
        {
            var episode = new Episode(library.Id, series.Id, season.Id, 1, null, null, null, Now);
            episode.AddFile(folder.Id, $@"Dizi\Season {season.IndexNumber:00}\Dizi S{season.IndexNumber:00}E01.mkv", 1000, Now)
                .RecordProbe("matroska,webm", Film, null, [new MediaStream(0, MediaStreamType.Video, "h264")], Now);
            items.Add(episode);
        }

        context.MediaLibraries.Add(library);
        context.MediaItems.AddRange(items);
        await context.SaveChangesAsync(Ct);
        return (series.Id, one.Id, two.Id);
    }
}
