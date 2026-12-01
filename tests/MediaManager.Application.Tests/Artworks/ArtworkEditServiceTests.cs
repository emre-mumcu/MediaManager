using System.Text;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Artworks;
using MediaManager.Application.Security;
using MediaManager.Application.Users;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediaManager.Application.Tests.Artworks;

/// <summary>Elle kare seçimi, yükleme ve otomatiğe dönüş (İB 6.6b).</summary>
public sealed class ArtworkEditServiceTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    private readonly TemporaryDirectory _cache = new("mm-art-edit-");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Chosen_frame_sets_all_three_images_and_automatic_generation_keeps_them()
    {
        using var database = await TestDatabase.CreateAsync();
        var itemId = await SeedAsync(database);
        var frames = new FakeVideoFrameSource();
        var renderer = new FakeArtworkRenderer();

        await using (var context = database.CreateContext())
        {
            Assert.Null(await Service(context, frames, renderer).UseFrameAsync(itemId, TimeSpan.FromSeconds(300), Ct));
        }

        Assert.Equal(TimeSpan.FromSeconds(300), Assert.Single(frames.Requests).Time);
        await using (var context = database.CreateContext())
        {
            var automatic = new ArtworkService(context, new FakeMediaFileSystem(), new FakeVideoFrameSource(), renderer, new PassThroughWriteGate(),
                Options.Create(new ArtworkOptions()), new FixedTimeProvider(Now), NullLogger<ArtworkService>.Instance);
            Assert.Equal(0, await automatic.RefreshAsync(await context.MediaLibraries.Select(l => l.Id).SingleAsync(Ct), new RecordingProgress(), Ct));
        }

        await using var check = database.CreateContext();
        var art = await check.Artworks.Where(a => a.MediaItemId == itemId).ToListAsync(Ct);
        Assert.Equal(3, art.Count);
        Assert.All(art, a => Assert.Equal((ArtworkSource.User, TimeSpan.FromSeconds(300).Ticks), (a.Source, a.FrameTimeTicks)));
    }

    [Fact]
    public async Task Upload_replaces_only_its_type_and_bad_or_large_files_are_rejected()
    {
        using var database = await TestDatabase.CreateAsync();
        var itemId = await SeedAsync(database);
        var renderer = new FakeArtworkRenderer();
        await using var context = database.CreateContext();
        var service = Service(context, new FakeVideoFrameSource(), renderer);

        Assert.Null(await service.UploadAsync(itemId, ArtworkType.Poster, Content("geçerli görsel"), Ct));
        Assert.Equal([ArtworkType.Poster], Assert.Single(renderer.RenderedFiles).Types);
        Assert.Null(await service.UploadAsync(itemId, ArtworkType.Backdrop, Content("geçerli görsel"), Ct));
        Assert.Contains(renderer.RenderedFiles, r => r.Types.Order().SequenceEqual([ArtworkType.Backdrop, ArtworkType.Thumb]));

        Assert.Equal(ArtworkEditError.NotAnImage, await service.UploadAsync(itemId, ArtworkType.Poster, Content("bozuk içerik"), Ct));
        Assert.Equal(ArtworkEditError.InvalidType, await service.UploadAsync(itemId, ArtworkType.Thumb, Content("x"), Ct));
        using var huge = new MemoryStream(new byte[ArtworkEditService.MaxUploadBytes + 1]);
        Assert.Equal(ArtworkEditError.TooLarge, await service.UploadAsync(itemId, ArtworkType.Poster, huge, Ct));
        Assert.Empty(Directory.GetFiles(Path.Combine(_cache.Path, "tmp")));
    }

    [Fact]
    public async Task Reset_removes_user_images_and_queues_automatic_generation()
    {
        using var database = await TestDatabase.CreateAsync();
        var itemId = await SeedAsync(database);
        var queue = new RecordingJobQueue();
        await using var context = database.CreateContext();
        var service = Service(context, new FakeVideoFrameSource(), new FakeArtworkRenderer(), queue);
        await service.UseFrameAsync(itemId, TimeSpan.FromSeconds(10), Ct);
        Assert.True((await service.GetAsync(itemId, Ct))!.HasUserArtwork);

        Assert.Null(await service.ResetAsync(itemId, Ct));

        Assert.Equal(0, await context.Artworks.CountAsync(a => a.MediaItemId == itemId, Ct));
        Assert.Equal(JobKind.ArtworkBatch, Assert.Single(queue.Enqueued).Kind);
    }

    [Fact]
    public async Task Only_editors_can_preview_or_change_images()
    {
        using var database = await TestDatabase.CreateAsync();
        var itemId = await SeedAsync(database);
        var userId = await database.CreateUserAsync();
        await using var context = database.CreateContext();
        var user = new ArtworkEditService(context, TestAccess.For(context, userId, new AccessProfile([AppRoles.User], null, false)),
            new FakeVideoFrameSource(), new FakeArtworkRenderer(), new RecordingJobQueue(), Paths(), new FixedTimeProvider(Now), NullLogger<ArtworkEditService>.Instance);

        Assert.Null(await user.GetAsync(itemId, Ct));
        Assert.Null(await user.PreviewAsync(itemId, TimeSpan.Zero, Ct));
        Assert.Equal(ArtworkEditError.Forbidden, await user.UseFrameAsync(itemId, TimeSpan.Zero, Ct));
        Assert.Equal(ArtworkEditError.Forbidden, await user.ResetAsync(itemId, Ct));
        Assert.NotNull(await Service(context, new FakeVideoFrameSource(), new FakeArtworkRenderer()).PreviewAsync(itemId, TimeSpan.FromSeconds(30), Ct));
    }

    public void Dispose() => _cache.Dispose();

    private static MemoryStream Content(string text) => new(Encoding.UTF8.GetBytes(text));

    private AppPaths Paths() => new(_cache.Path, _cache.Path, _cache.Path, _cache.Path, _cache.Path, _cache.Path, _cache.Path);

    private ArtworkEditService Service(Infrastructure.Persistence.MediaDbContext context, FakeVideoFrameSource frames, FakeArtworkRenderer renderer, RecordingJobQueue? queue = null) =>
        new(context, TestAccess.Administrator(context), frames, renderer, queue ?? new RecordingJobQueue(), Paths(), new FixedTimeProvider(Now),
            NullLogger<ArtworkEditService>.Instance);

    private static async Task<Guid> SeedAsync(TestDatabase database)
    {
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        var folder = library.AddFolder(@"D:\Filmler", Now);
        folder.UpdateStatus(SourceStatus.Online, Now);
        var movie = new Movie(library.Id, "Film", 2010, Now);
        movie.AddFile(folder.Id, "Film (2010).mkv", 1000, Now)
            .RecordProbe("matroska,webm", TimeSpan.FromMinutes(90), null, [new MediaStream(0, MediaStreamType.Video, "h264")], Now);
        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        context.MediaItems.Add(movie);
        await context.SaveChangesAsync(Ct);
        return movie.Id;
    }
}
