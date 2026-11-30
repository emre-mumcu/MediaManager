using MediaManager.Application.Media;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Testing;

namespace MediaManager.Application.Tests.Media;

/// <summary>Kütüphane kartlarındaki çevrimdışı durumu (ADR-0028 D6, İB 4.5).</summary>
public sealed class MediaQueriesTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(SourceStatus.Online, false)]
    [InlineData(SourceStatus.Offline, true)]
    [InlineData(SourceStatus.AccessDenied, true)]
    [InlineData(SourceStatus.Unknown, true)]
    public async Task Card_is_offline_when_no_file_is_in_an_online_folder(SourceStatus status, bool expectedOffline)
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await SeedAsync(database, [status]);

        var card = Assert.Single(await QueryAsync(database, libraryId));

        Assert.Equal(expectedOffline, card.IsOffline);
    }

    [Fact]
    public async Task One_reachable_copy_is_enough_to_be_online()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await SeedAsync(database, [SourceStatus.Offline, SourceStatus.Online]);

        Assert.False(Assert.Single(await QueryAsync(database, libraryId)).IsOffline);
    }

    private static async Task<IReadOnlyList<MediaCard>> QueryAsync(TestDatabase database, Guid libraryId)
    {
        await using var context = database.CreateContext();
        return await new MediaQueries(context, TestAccess.Administrator(context)).GetLibraryItemsAsync(libraryId, Ct);
    }

    /// <summary>Her klasör durumu için ayrı bir klasör ve aynı öğeye ait birer dosya oluşturur.</summary>
    private static async Task<Guid> SeedAsync(TestDatabase database, SourceStatus[] folderStatuses)
    {
        await using var context = database.CreateContext();
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        for (var i = 0; i < folderStatuses.Length; i++)
        {
            library.AddFolder($@"D:\Kaynak{i}", Now).UpdateStatus(folderStatuses[i], Now);
        }

        context.MediaLibraries.Add(library);
        var movie = new Movie(library.Id, "Film", 2020, Now);
        foreach (var folder in library.Folders)
        {
            movie.AddFile(folder.Id, "Film.mkv", 1, Now);
        }

        context.MediaItems.Add(movie);
        await context.SaveChangesAsync(Ct);
        return library.Id;
    }
}
