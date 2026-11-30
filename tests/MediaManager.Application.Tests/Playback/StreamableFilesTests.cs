using MediaManager.Application.Playback;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Tests.Playback;

public sealed class StreamableFilesTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("film.mp4", "video/mp4")]
    [InlineData("film.MKV", "video/x-matroska")]
    [InlineData("film.webm", "video/webm")]
    [InlineData("film.vob", "application/octet-stream")]
    public async Task Existing_file_in_online_folder_is_resolved(string name, string contentType)
    {
        using var database = await TestDatabase.CreateAsync();
        var fileId = await SeedAsync(database, @"D:\Filmler", name, SourceStatus.Online);
        var fileSystem = new FakeMediaFileSystem().AddFile(@"D:\Filmler", name, size: 4096);

        var (status, file) = await ResolveAsync(database, fileSystem, fileId);

        Assert.Equal(StreamLookupStatus.Found, status);
        Assert.Equal((Path.Combine(@"D:\Filmler", name), contentType, 4096L), (file!.FullPath, file.ContentType, file.Length));
    }

    [Fact]
    public async Task Offline_folder_is_reported_as_offline()
    {
        using var database = await TestDatabase.CreateAsync();
        var fileId = await SeedAsync(database, @"F:\USB", "a.mp4", SourceStatus.Online);

        var (status, _) = await ResolveAsync(database, new FakeMediaFileSystem(), fileId);

        Assert.Equal(StreamLookupStatus.SourceOffline, status);
    }

    [Fact]
    public async Task Deleted_or_reparse_point_file_and_unknown_id_are_not_found()
    {
        using var database = await TestDatabase.CreateAsync();
        var fileId = await SeedAsync(database, @"D:\Filmler", "silindi.mp4", SourceStatus.Online);
        var fileSystem = new FakeMediaFileSystem().AddEmptyFolder(@"D:\Filmler");

        Assert.Equal(StreamLookupStatus.NotFound, (await ResolveAsync(database, fileSystem, fileId)).Status);
        Assert.Equal(StreamLookupStatus.NotFound, (await ResolveAsync(database, fileSystem, Guid.CreateVersion7())).Status);
    }

    [Fact]
    public async Task Tampered_relative_path_is_never_resolved()
    {
        // Veritabanı doğrudan değiştirilse bile klasör dışına çıkan yol sunulmaz (S3).
        using var database = await TestDatabase.CreateAsync();
        var fileId = await SeedAsync(database, @"D:\Filmler", "a.mp4", SourceStatus.Online);
        await using (var context = database.CreateContext())
        {
            await context.Database.ExecuteSqlAsync($"UPDATE MediaFile SET RelativePath = {@"..\Windows\win.ini"}", Ct);
        }

        var fileSystem = new FakeMediaFileSystem().AddFile(@"D:\Filmler", @"..\Windows\win.ini");

        Assert.Equal(StreamLookupStatus.NotFound, (await ResolveAsync(database, fileSystem, fileId)).Status);
    }

    private static async Task<(StreamLookupStatus Status, StreamableFile? File)> ResolveAsync(TestDatabase database, FakeMediaFileSystem fileSystem, Guid fileId)
    {
        await using var context = database.CreateContext();
        return await new StreamableFiles(context, fileSystem, TestAccess.Administrator(context)).ResolveAsync(fileId, Ct);
    }

    private static async Task<Guid> SeedAsync(TestDatabase database, string folderPath, string fileName, SourceStatus status)
    {
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        var folder = library.AddFolder(folderPath, Now);
        folder.UpdateStatus(status, Now);
        var video = new Video(library.Id, fileName, Now);
        var file = video.AddFile(folder.Id, fileName, 4096, Now);

        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        context.MediaItems.Add(video);
        await context.SaveChangesAsync(Ct);
        return file.Id;
    }
}
