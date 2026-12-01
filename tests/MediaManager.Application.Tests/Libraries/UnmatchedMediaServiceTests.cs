using MediaManager.Application.Libraries;
using MediaManager.Application.Security;
using MediaManager.Application.Users;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Tests.Libraries;

/// <summary>Eşleşmemiş içerik listesi ve "eşleşti" işareti (İB 6.7).</summary>
public sealed class UnmatchedMediaServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unmatched_items_are_listed_with_their_path_and_leave_the_list_when_marked()
    {
        using var database = await TestDatabase.CreateAsync();
        var (unmatched, matched) = await SeedAsync(database);
        await using var context = database.CreateContext();
        var service = new UnmatchedMediaService(context, TestAccess.Administrator(context), new FixedTimeProvider(Now));

        var list = (await service.ListAsync(Ct))!;
        var item = Assert.Single(list.Items);
        Assert.Equal((unmatched, "Filmler", @"D:\Filmler\garip_dosya.mkv", 1), (item.Id, item.LibraryName, item.Path, list.Total));

        Assert.False(await service.MarkMatchedAsync(matched, Ct));
        Assert.True(await service.MarkMatchedAsync(unmatched, Ct));
        Assert.Empty((await service.ListAsync(Ct))!.Items);
    }

    [Fact]
    public async Task Only_library_managers_see_or_change_unmatched_items()
    {
        using var database = await TestDatabase.CreateAsync();
        var (unmatched, _) = await SeedAsync(database);
        await using var context = database.CreateContext();
        var familyAdmin = new UnmatchedMediaService(context,
            TestAccess.For(context, Guid.CreateVersion7(), new AccessProfile([AppRoles.FamilyAdmin], null, false)), new FixedTimeProvider(Now));

        Assert.Null(await familyAdmin.ListAsync(Ct));
        Assert.False(await familyAdmin.MarkMatchedAsync(unmatched, Ct));
        Assert.True(await context.MediaItems.Where(i => i.Id == unmatched).Select(i => i.IsUnmatched).SingleAsync(Ct));
    }

    private static async Task<(Guid Unmatched, Guid Matched)> SeedAsync(TestDatabase database)
    {
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        var folder = library.AddFolder(@"D:\Filmler", Now);
        var odd = new Video(library.Id, "garip_dosya", Now);
        odd.AddFile(folder.Id, "garip_dosya.mkv", 1, Now);
        odd.SetUnmatched(true, Now);
        var film = new Movie(library.Id, "Film", 2010, Now);
        film.AddFile(folder.Id, "Film (2010).mkv", 1, Now);
        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        context.MediaItems.AddRange(odd, film);
        await context.SaveChangesAsync(Ct);
        return (odd.Id, film.Id);
    }
}
