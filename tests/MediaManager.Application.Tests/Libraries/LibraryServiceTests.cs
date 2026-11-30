using MediaManager.Application.Libraries;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Operations;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Tests.Libraries;

public sealed class LibraryServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Creating_a_library_saves_folder_status_and_queues_a_scan()
    {
        using var database = await TestDatabase.CreateAsync();
        var fileSystem = new FakeMediaFileSystem().AddEmptyFolder(@"D:\Filmler");
        var queue = new RecordingJobQueue();

        var result = await CreateAsync(database, fileSystem, queue, "Filmler", LibraryKind.Movies, @"D:\Filmler\");

        Assert.True(result.Succeeded, result.Error?.ToString());
        await using var context = database.CreateContext();
        var library = await context.MediaLibraries.Include(l => l.Folders).SingleAsync(Ct);
        Assert.Equal((@"D:\Filmler", SourceStatus.Online), (library.Folders.Single().Path, library.Folders.Single().Status));
        Assert.Equal([(JobKind.LibraryScan, (Guid?)library.Id)], queue.Enqueued);
    }

    [Fact]
    public async Task Unreachable_folder_is_accepted_as_offline()
    {
        using var database = await TestDatabase.CreateAsync();

        var result = await CreateAsync(database, new FakeMediaFileSystem(), new RecordingJobQueue(), "USB", LibraryKind.Videos, @"F:\USB");

        Assert.True(result.Succeeded);
        await using var context = database.CreateContext();
        Assert.Equal(SourceStatus.Offline, (await context.LibraryFolders.SingleAsync(Ct)).Status);
    }

    [Theory]
    [InlineData("Filmler", LibraryKind.TvShows, @"D:\x", LibraryError.UnsupportedKind)]
    [InlineData("  ", LibraryKind.Movies, @"D:\x", LibraryError.NameInvalid)]
    [InlineData("Göreli", LibraryKind.Movies, @"Filmler", LibraryError.FolderPathNotAbsolute)]
    [InlineData("Boş", LibraryKind.Movies, "", LibraryError.FolderPathNotAbsolute)]
    public async Task Invalid_input_is_reported_without_saving(string name, LibraryKind kind, string folder, LibraryError expected)
    {
        using var database = await TestDatabase.CreateAsync();
        var queue = new RecordingJobQueue();

        var result = await CreateAsync(database, new FakeMediaFileSystem(), queue, name, kind, folder);

        Assert.False(result.Succeeded);
        Assert.Equal(expected, result.Error);
        Assert.Empty(queue.Enqueued);
        await using var context = database.CreateContext();
        Assert.Equal(0, await context.MediaLibraries.CountAsync(Ct));
    }

    [Fact]
    public async Task Library_names_are_unique_ignoring_case_and_turkish_i()
    {
        using var database = await TestDatabase.CreateAsync();
        var fileSystem = new FakeMediaFileSystem();
        await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Filmler", LibraryKind.Movies, @"D:\A");

        var duplicate = await CreateAsync(database, fileSystem, new RecordingJobQueue(), "FİLMLER", LibraryKind.Movies, @"D:\B");

        Assert.False(duplicate.Succeeded);
        Assert.Equal(LibraryError.NameTaken, duplicate.Error);
    }

    [Fact]
    public async Task Adding_a_nested_folder_fails_and_a_sibling_folder_queues_scan()
    {
        using var database = await TestDatabase.CreateAsync();
        var fileSystem = new FakeMediaFileSystem().AddEmptyFolder(@"D:\Filmler").AddEmptyFolder(@"E:\Filmler2");
        var libraryId = (await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Filmler", LibraryKind.Movies, @"D:\Filmler")).Id!.Value;
        var queue = new RecordingJobQueue();

        await using var context = database.CreateContext();
        var service = new LibraryService(context, fileSystem, queue, new FixedTimeProvider(Now), TestAccess.Administrator(context));
        var nested = await service.AddFolderAsync(libraryId, @"D:\Filmler\Yeni", Ct);
        var sibling = await service.AddFolderAsync(libraryId, @"E:\Filmler2", Ct);
        var details = await service.GetAsync(libraryId, Ct);

        Assert.Equal(LibraryError.FoldersNested, nested.Error);
        Assert.True(sibling.Succeeded);
        Assert.Equal(2, details!.Library.Folders.Count);
        Assert.Equal([(JobKind.LibraryScan, (Guid?)libraryId)], queue.Enqueued);
    }

    [Fact]
    public async Task Navigation_links_are_sorted_by_turkish_name()
    {
        using var database = await TestDatabase.CreateAsync();
        var fileSystem = new FakeMediaFileSystem();
        await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Videolar", LibraryKind.Videos, @"D:\V");
        await CreateAsync(database, fileSystem, new RecordingJobQueue(), "İzlenecekler", LibraryKind.Movies, @"D:\I");
        await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Çizgi Filmler", LibraryKind.Movies, @"D:\C");

        await using var context = database.CreateContext();
        var links = await new LibraryService(context, fileSystem, new RecordingJobQueue(), new FixedTimeProvider(Now), TestAccess.Administrator(context)).ListLinksAsync(Ct);

        Assert.Equal(["Çizgi Filmler", "İzlenecekler", "Videolar"], links.Select(l => l.Name));
        Assert.Equal(LibraryKind.Videos, links[^1].Kind);
    }

    [Fact]
    public async Task Duplicate_folder_and_missing_library_have_their_own_codes()
    {
        using var database = await TestDatabase.CreateAsync();
        var fileSystem = new FakeMediaFileSystem().AddEmptyFolder(@"D:\Filmler");
        var libraryId = (await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Filmler", LibraryKind.Movies, @"D:\Filmler")).Id!.Value;

        await using var context = database.CreateContext();
        var service = new LibraryService(context, fileSystem, new RecordingJobQueue(), new FixedTimeProvider(Now), TestAccess.Administrator(context));

        Assert.Equal(LibraryError.FolderAlreadyInLibrary, (await service.AddFolderAsync(libraryId, @"d:\filmler\", Ct)).Error);
        Assert.Equal(LibraryError.LibraryNotFound, (await service.AddFolderAsync(Guid.CreateVersion7(), @"E:\X", Ct)).Error);
        Assert.Equal(LibraryError.FolderPathTooLong, (await service.AddFolderAsync(libraryId, @"E:\" + new string('a', 1100), Ct)).Error);
    }

    private static async Task<OperationResult> CreateAsync(
        TestDatabase database, FakeMediaFileSystem fileSystem, RecordingJobQueue queue, string name, LibraryKind kind, string folder)
    {
        await using var context = database.CreateContext();
        return await new LibraryService(context, fileSystem, queue, new FixedTimeProvider(Now), TestAccess.Administrator(context)).CreateAsync(name, kind, folder, Ct);
    }
}
