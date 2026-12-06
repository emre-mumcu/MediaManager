using MediaManager.Application.Abstractions;
using MediaManager.Application.Photos;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Photos;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Application.Tests.Photos;

public sealed class PhotoProcessingServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Exif_metadata_timeline_date_and_grid_image_are_recorded_and_unsupported_formats_are_only_marked()
    {
        using var database = await TestDatabase.CreateAsync();
        var (libraryId, jpegId, heicId) = await SeedAsync(database);
        var taken = new DateTime(2019, 8, 3, 18, 45, 10);
        var imaging = new FakeImaging(new PhotoInfo(4000, 3000, 6, taken, TakenAtSource.Exif, "Canon", "Canon EOS R6", Iso: 200));

        var processed = await ProcessAsync(database, imaging, libraryId);

        Assert.Equal(2, processed);
        Assert.Equal(["IMG_1.jpg"], imaging.Read);
        await using var context = database.CreateContext();
        var jpeg = await context.PhotoMetadata.SingleAsync(p => p.MediaItemId == jpegId, Ct);
        Assert.True(jpeg.IsSupported);
        Assert.Equal(("jpeg", 4000, 3000, 6, 200), (jpeg.Format, jpeg.Width, jpeg.Height, jpeg.Orientation, jpeg.Iso));
        Assert.Equal("Canon EOS R6", jpeg.CameraModel);
        Assert.Equal(taken, (await context.MediaItems.SingleAsync(i => i.Id == jpegId, Ct)).DateTaken);
        var thumb = await context.Artworks.SingleAsync(a => a.MediaItemId == jpegId, Ct);
        Assert.Equal((ArtworkType.Thumb, ArtworkSource.PhotoFile), (thumb.Type, thumb.Source));

        var heic = await context.PhotoMetadata.SingleAsync(p => p.MediaItemId == heicId, Ct);
        Assert.False(heic.IsSupported);
        Assert.Equal("heic", heic.Format);
        Assert.False(await context.Artworks.AnyAsync(a => a.MediaItemId == heicId, Ct));
        Assert.All(await context.MediaFiles.ToListAsync(Ct), file => Assert.NotNull(file.ProbedAt));

        // İşlenmiş fotoğraflar yeniden işlenmez.
        Assert.Equal(0, await ProcessAsync(database, imaging, libraryId));
    }

    [Fact]
    public async Task Undecodable_photo_is_recorded_as_a_failure_without_stopping_the_batch()
    {
        using var database = await TestDatabase.CreateAsync();
        var (libraryId, jpegId, _) = await SeedAsync(database);

        await ProcessAsync(database, new FakeImaging(null), libraryId);

        await using var context = database.CreateContext();
        var file = await context.MediaFiles.SingleAsync(f => f.MediaItemId == jpegId, Ct);
        Assert.NotNull(file.ProbeError);
        Assert.True((await context.PhotoMetadata.SingleAsync(p => p.MediaItemId == jpegId, Ct)).IsSupported);
    }

    private static async Task<int> ProcessAsync(TestDatabase database, IPhotoImaging imaging, Guid libraryId)
    {
        await using var context = database.CreateContext();
        var service = new PhotoProcessingService(context, imaging, new PassThroughWriteGate(), new FixedTimeProvider(Now), NullLogger<PhotoProcessingService>.Instance);
        return await service.ProcessPendingAsync(libraryId, new RecordingProgress(), Ct);
    }

    private static async Task<(Guid LibraryId, Guid Jpeg, Guid Heic)> SeedAsync(TestDatabase database)
    {
        var library = MediaLibrary.Create("Fotoğraflar", LibraryKind.Photos, Now);
        var folder = library.AddFolder(@"E:\Foto", Now);
        folder.UpdateStatus(SourceStatus.Online, Now);
        var jpeg = new Photo(library.Id, "IMG_1", Now);
        jpeg.AddFile(folder.Id, "IMG_1.jpg", 1000, Now);
        var heic = new Photo(library.Id, "IMG_2", Now);
        heic.AddFile(folder.Id, "IMG_2.heic", 1000, Now);

        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        context.MediaItems.AddRange(jpeg, heic);
        await context.SaveChangesAsync(Ct);
        return (library.Id, jpeg.Id, heic.Id);
    }

    private sealed class FakeImaging(PhotoInfo? info) : IPhotoImaging
    {
        public List<string> Read { get; } = [];

        PhotoInfo? IPhotoImaging.Read(string fullPath, DateTime fileModifiedLocal)
        {
            lock (Read)
            {
                Read.Add(Path.GetFileName(fullPath));
            }

            return info;
        }

        public RenderedPhoto? RenderGrid(string fullPath, Guid mediaItemId, CancellationToken cancellationToken) =>
            new($@"photos\{mediaItemId:N}\grid.webp", 400, 300);

        public string? GetOrRenderView(string fullPath, Guid mediaItemId, DateTime sourceModifiedUtc, CancellationToken cancellationToken) => null;
    }
}
