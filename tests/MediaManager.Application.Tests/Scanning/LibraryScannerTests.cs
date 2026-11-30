using MediaManager.Application.Scanning;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Application.Tests.Scanning;

public sealed class LibraryScannerTests
{
    private const string MoviesFolder = @"D:\Filmler";
    private static readonly DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task New_videos_become_movies_or_videos_and_other_files_are_ignored()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(MoviesFolder, @"Babam ve Oğlum (2005)\Babam ve Oğlum (2005).mkv")
            .AddFile(MoviesFolder, @"Babam ve Oğlum (2005)\Babam ve Oğlum (2005).tr.srt")
            .AddFile(MoviesFolder, @"Babam ve Oğlum (2005)\poster.jpg")
            .AddFile(MoviesFolder, "tatil videosu.mp4");

        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal(new ScanSummary(FilesSeen: 2, Added: 2, Changed: 0, Skipped: 0, OfflineFolders: 0), summary);
        await using var context = database.CreateContext();
        var movie = await context.MediaItems.OfType<Movie>().Include(m => m.Files).SingleAsync(Ct);
        Assert.Equal(("Babam ve Oğlum", 2005), (movie.Title, movie.Year));
        Assert.Equal(@"Babam ve Oğlum (2005)\Babam ve Oğlum (2005).mkv", Assert.Single(movie.Files).RelativePath);
        Assert.Equal("tatil videosu", (await context.MediaItems.OfType<Video>().SingleAsync(Ct)).Title);
    }

    [Fact]
    public async Task Samples_and_system_folders_are_ignored_and_extras_are_not_added_as_movies()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(MoviesFolder, @"Film (2010)\Film (2010) - 4K.mkv")
            .AddFile(MoviesFolder, @"Film (2010)\Film (2010)-sample.mkv")
            .AddFile(MoviesFolder, @"Film (2010)\Trailers\Fragman.mkv")
            .AddFile(MoviesFolder, @"Film (2010)\Film (2010)-trailer.mkv")
            .AddFile(MoviesFolder, @"@eaDir\Film (2010).mkv\SYNOFILE.mkv")
            .AddFile(MoviesFolder, @"$RECYCLE.BIN\Eski (1999).mkv");

        var summary = await ScanAsync(database, fileSystem, libraryId);

        // Ekstralar görüldü ama eklenmedi (İB 6.3'te ait oldukları filme bağlanacak); örnek ve sistem dosyaları hiç sayılmaz.
        Assert.Equal(new ScanSummary(FilesSeen: 3, Added: 1, Changed: 0, Skipped: 2, OfflineFolders: 0), summary);
        await using var context = database.CreateContext();
        var movie = await context.MediaItems.OfType<Movie>().SingleAsync(Ct);
        Assert.Equal(("Film", 2010), (movie.Title, movie.Year));
    }

    [Fact]
    public async Task Videos_library_never_creates_movies()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Videos, @"E:\Videolar");
        var fileSystem = new FakeMediaFileSystem().AddFile(@"E:\Videolar", "Düğün (2019).mp4");

        await ScanAsync(database, fileSystem, libraryId);

        await using var context = database.CreateContext();
        Assert.IsType<Video>(await context.MediaItems.SingleAsync(Ct));
    }

    [Fact]
    public async Task Rescanning_unchanged_folder_adds_nothing_and_changed_file_needs_new_probe()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem().AddFile(MoviesFolder, "A (2001).mkv", size: 100).AddFile(MoviesFolder, "B (2002).mkv", size: 100);
        await ScanAsync(database, fileSystem, libraryId);
        await MarkAllProbedAsync(database);

        var unchanged = await ScanAsync(database, fileSystem, libraryId);
        fileSystem.AddFile(MoviesFolder, "a (2001).MKV", size: 999);
        var changed = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal((0, 0), (unchanged.Added, unchanged.Changed));
        Assert.Equal((0, 1), (changed.Added, changed.Changed));
        await using var context = database.CreateContext();
        Assert.Equal(2, await context.MediaItems.CountAsync(Ct));
        Assert.Equal(1, await context.MediaFiles.CountAsync(f => f.ProbedAt == null, Ct));
    }

    [Fact]
    public async Task Offline_folder_is_marked_and_its_items_are_kept()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, @"F:\USB");
        var fileSystem = new FakeMediaFileSystem().AddFile(@"F:\USB", "A (2001).mkv");
        await ScanAsync(database, fileSystem, libraryId);

        fileSystem.RemoveFolder(@"F:\USB");
        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal(1, summary.OfflineFolders);
        await using var context = database.CreateContext();
        var folder = await context.LibraryFolders.SingleAsync(Ct);
        Assert.Equal(SourceStatus.Offline, folder.Status);
        Assert.Equal(Now, folder.LastOnlineAt);
        Assert.Equal(1, await context.MediaItems.CountAsync(Ct));
    }

    [Fact]
    public async Task Files_with_unsafe_relative_paths_are_skipped()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem().AddFile(MoviesFolder, @"..\dışarı (2001).mkv").AddFile(MoviesFolder, "içeri (2002).mkv");

        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal((1, 1), (summary.Added, summary.Skipped));
    }

    [Fact]
    public async Task Large_folders_are_saved_in_batches()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Videos, @"E:\Çok");
        var fileSystem = new FakeMediaFileSystem();
        for (var i = 0; i < LibraryScanner.BatchSize + 20; i++)
        {
            fileSystem.AddFile(@"E:\Çok", $"video {i}.mp4");
        }

        var progress = new RecordingProgress();
        var summary = await ScanAsync(database, fileSystem, libraryId, progress);

        Assert.Equal(LibraryScanner.BatchSize + 20, summary.Added);
        Assert.Single(progress.Reports);
    }

    [Theory]
    [InlineData(LibraryKind.TvShows)]
    [InlineData(LibraryKind.Photos)]
    public async Task Unsupported_library_kinds_fail_clearly(LibraryKind kind)
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, kind, @"E:\x");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => ScanAsync(database, new FakeMediaFileSystem(), libraryId));
        Assert.Contains("desteklenmiyor", exception.Message, StringComparison.Ordinal);
    }

    private static async Task<Guid> CreateLibraryAsync(TestDatabase database, LibraryKind kind, string folder)
    {
        var library = MediaLibrary.Create($"Kütüphane {Guid.NewGuid():N}", kind, Now);
        library.AddFolder(folder, Now);
        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        await context.SaveChangesAsync(Ct);
        return library.Id;
    }

    private static async Task<ScanSummary> ScanAsync(TestDatabase database, FakeMediaFileSystem fileSystem, Guid libraryId, RecordingProgress? progress = null)
    {
        await using var context = database.CreateContext();
        var scanner = new LibraryScanner(context, fileSystem, new PassThroughWriteGate(), new FixedTimeProvider(Now), NullLogger<LibraryScanner>.Instance);
        return await scanner.ScanAsync(libraryId, progress ?? new RecordingProgress(), Ct);
    }

    private static async Task MarkAllProbedAsync(TestDatabase database)
    {
        await using var context = database.CreateContext();
        foreach (var file in await context.MediaFiles.ToListAsync(Ct))
        {
            file.RecordProbe(null, null, null, [], Now);
        }

        await context.SaveChangesAsync(Ct);
    }
}
