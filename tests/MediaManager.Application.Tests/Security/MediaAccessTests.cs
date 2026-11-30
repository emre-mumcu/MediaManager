using MediaManager.Application.Libraries;
using MediaManager.Application.Media;
using MediaManager.Application.Playback;
using MediaManager.Application.Security;
using MediaManager.Application.Users;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Playback;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MediaManager.Application.Tests.Security;

/// <summary>Kütüphane erişimi ve ebeveyn kontrolü (İB 5.4, ADR-0015; Phase 5 kabul kriterleri 3–4).</summary>
public sealed class MediaAccessTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Administrators_see_every_library_and_item()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);

        await using var context = database.CreateContext();
        var access = TestAccess.For(context, Guid.CreateVersion7(), new AccessProfile([AppRoles.SuperAdmin], 7, true));

        Assert.Equal(2, await (await access.LibrariesAsync(Ct)).CountAsync(Ct));
        Assert.Equal(seed.AllTitles.Order(StringComparer.Ordinal), await TitlesAsync(access));
        Assert.True((await access.GetContextAsync(Ct)).CanManageLibraries);
    }

    [Fact]
    public async Task Users_see_only_granted_libraries()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var user = await database.CreateUserAsync();
        await GrantAsync(database, user, seed.Movies);

        await using var context = database.CreateContext();
        var access = TestAccess.For(context, user, new AccessProfile([AppRoles.User], null, false));

        Assert.Equal([seed.Movies], await (await access.LibrariesAsync(Ct)).Select(l => l.Id).ToListAsync(Ct));
        Assert.Equal(["Film 13", "Film 18", "Film 7", "Film derecesiz"], await TitlesAsync(access));
        Assert.False(await access.CanSeeItemAsync(seed.HomeVideo, Ct));
        Assert.False((await access.GetContextAsync(Ct)).CanManageLibraries);
    }

    [Theory]
    [InlineData(7, false, new[] { "Film 7", "Film derecesiz" })]
    [InlineData(13, false, new[] { "Film 13", "Film 7", "Film derecesiz" })]
    [InlineData(13, true, new[] { "Film 13", "Film 7" })]
    [InlineData(null, true, new[] { "Film 13", "Film 18", "Film 7" })]
    public async Task Parental_limit_filters_by_rating_and_optionally_hides_unrated(int? maxAge, bool hideUnrated, string[] expected)
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var child = await database.CreateUserAsync();
        await GrantAsync(database, child, seed.Movies);

        await using var context = database.CreateContext();
        var access = TestAccess.For(context, child, new AccessProfile([AppRoles.Child], maxAge, hideUnrated));

        Assert.Equal(expected, await TitlesAsync(access));
    }

    [Fact]
    public async Task Item_without_a_rating_uses_the_library_default()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        await using (var context = database.CreateContext())
        {
            var library = await context.MediaLibraries.SingleAsync(l => l.Id == seed.Movies, Ct);
            library.SetDefaultContentRating(await RatingAsync(context, "16+"));
            await context.SaveChangesAsync(Ct);
        }

        var child = await database.CreateUserAsync();
        await GrantAsync(database, child, seed.Movies);
        await using var check = database.CreateContext();
        var access = TestAccess.For(check, child, new AccessProfile([AppRoles.Child], 13, true));

        // "Film derecesiz" artık kütüphanenin 16+ varsayılanını taşır; kendi derecesi olan öğeler etkilenmez.
        Assert.Equal(["Film 13", "Film 7"], await TitlesAsync(access));
    }

    [Fact]
    public async Task Extras_inherit_their_parents_rating_unless_they_have_their_own()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        await AddExtraAsync(database, seed, "Fragman 18", "Film 18");
        await AddExtraAsync(database, seed, "Fragman derecesiz", "Film derecesiz");
        await AddExtraAsync(database, seed, "Fragman 7 (kendi)", "Film 18", ownRating: "7+");
        var child = await database.CreateUserAsync();
        await GrantAsync(database, child, seed.Movies);

        await using (var context = database.CreateContext())
        {
            var access = TestAccess.For(context, child, new AccessProfile([AppRoles.Child], 13, false));
            Assert.Equal(["Film 13", "Film 7", "Film derecesiz", "Fragman 7 (kendi)", "Fragman derecesiz"], await TitlesAsync(access));
        }

        await using (var context = database.CreateContext())
        {
            var strict = TestAccess.For(context, child, new AccessProfile([AppRoles.Child], 13, true));
            Assert.Equal(["Film 13", "Film 7", "Fragman 7 (kendi)"], await TitlesAsync(strict));
        }
    }

    [Fact]
    public async Task Extras_are_listed_on_their_item_and_not_in_the_library()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var trailer = await AddExtraAsync(database, seed, "Fragman", "Film 7");
        await AddExtraAsync(database, seed, "Kamera arkası 18", "Film 18");
        var user = await database.CreateUserAsync();
        await GrantAsync(database, user, seed.Movies);

        await using var context = database.CreateContext();
        var access = TestAccess.For(context, user, new AccessProfile([AppRoles.User], null, false));
        var queries = new MediaQueries(context, access);

        Assert.Equal(4, (await queries.GetLibraryItemsAsync(seed.Movies, Ct)).Count);
        Assert.Equal(4, (await queries.GetRecentlyAddedAsync(seed.Movies, 10, Ct)).Count);
        var film7 = await context.MediaItems.Where(i => i.Title == "Film 7").Select(i => i.Id).SingleAsync(Ct);
        var details = await queries.GetItemAsync(film7, Ct);
        var extra = Assert.Single(details!.Extras!);
        Assert.Equal((trailer, "Fragman", ExtraType.Trailer), (extra.Id, extra.Title, extra.Type));
        var extraDetails = await queries.GetItemAsync(trailer, Ct);
        Assert.Equal((film7, "Film 7", ExtraType.Trailer), (extraDetails!.ParentId, extraDetails.ParentTitle, extraDetails.ExtraType));

        var service = new LibraryService(context, new FakeMediaFileSystem(), new RecordingJobQueue(), new FixedTimeProvider(Now), access);
        Assert.Equal(4, (await service.GetAsync(seed.Movies, Ct))!.Library.ItemCount);
    }

    [Fact]
    public async Task Missing_or_inactive_account_sees_nothing()
    {
        using var database = await TestDatabase.CreateAsync();
        await SeedAsync(database);

        await using var context = database.CreateContext();
        var access = TestAccess.For(context, Guid.CreateVersion7(), profile: null);

        Assert.Empty(await TitlesAsync(access));
        Assert.Equal(0, await (await access.LibrariesAsync(Ct)).CountAsync(Ct));
    }

    [Fact]
    public async Task Library_management_is_forbidden_for_regular_users()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var user = await database.CreateUserAsync();
        await GrantAsync(database, user, seed.Movies);
        var queue = new RecordingJobQueue();

        await using var context = database.CreateContext();
        var service = new LibraryService(context, new FakeMediaFileSystem(), queue, new FixedTimeProvider(Now),
            TestAccess.For(context, user, new AccessProfile([AppRoles.User], null, false)));

        Assert.Equal(LibraryError.Forbidden, (await service.CreateAsync("Yeni", LibraryKind.Movies, @"E:\Yeni", Ct)).Error);
        Assert.Equal(LibraryError.Forbidden, (await service.AddFolderAsync(seed.Movies, @"E:\Ek", Ct)).Error);
        Assert.Equal(LibraryError.Forbidden, (await service.ScanAsync(seed.Movies, Ct)).Error);
        Assert.Empty(queue.Enqueued);

        // Görebildiği kütüphanenin ayrıntısı gelir, ama sunucu yolları ve işler gelmez; görmediği kütüphane "yok"tur.
        var details = await service.GetAsync(seed.Movies, Ct);
        Assert.NotNull(details);
        Assert.False(details.CanManage);
        Assert.Empty(details.Library.Folders);
        Assert.Empty(details.RecentJobs);
        Assert.Null(await service.GetAsync(seed.HomeVideos, Ct));
        Assert.All(await service.ListAsync(Ct), summary => Assert.Empty(summary.Folders));
    }

    [Fact]
    public async Task Item_details_streams_and_progress_hide_inaccessible_items()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var child = await database.CreateUserAsync();
        await GrantAsync(database, child, seed.Movies);
        var fileSystem = new FakeMediaFileSystem().AddFile(@"D:\Filmler", "Film 18.mkv");

        await using var context = database.CreateContext();
        var access = TestAccess.For(context, child, new AccessProfile([AppRoles.Child], 13, false));
        var adultFile = await context.MediaFiles.Where(f => f.MediaItemId == seed.Adult).Select(f => f.Id).SingleAsync(Ct);

        Assert.Null(await new MediaQueries(context, access).GetItemAsync(seed.Adult, Ct));
        Assert.Null(await new MediaQueries(context, access).GetItemAsync(seed.HomeVideo, Ct));
        Assert.Equal(StreamLookupStatus.NotFound, (await new StreamableFiles(context, fileSystem, access).ResolveAsync(adultFile, Ct)).Status);
        var progress = new PlaybackProgressService(context, new FixedCurrentUser(child), Options.Create(new PlaybackOptions()), new FixedTimeProvider(Now), access);
        Assert.Null(await progress.ReportAsync(adultFile, TimeSpan.FromMinutes(5), Ct));
    }

    [Fact]
    public async Task Continue_watching_drops_items_that_became_inaccessible()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var user = await database.CreateUserAsync();
        await GrantAsync(database, user, seed.Movies);
        await using (var context = database.CreateContext())
        {
            var file = await context.MediaFiles.SingleAsync(f => f.MediaItemId == seed.Adult, Ct);
            file.RecordProbe("matroska,webm", TimeSpan.FromHours(2), null, [], Now);
            await context.SaveChangesAsync(Ct);
            var service = new PlaybackProgressService(context, new FixedCurrentUser(user), Options.Create(new PlaybackOptions()), new FixedTimeProvider(Now),
                TestAccess.For(context, user, new AccessProfile([AppRoles.User], null, false)));
            Assert.Equal(ProgressOutcome.InProgress, await service.ReportAsync(file.Id, TimeSpan.FromMinutes(30), Ct));
            Assert.Single(await service.GetContinueWatchingAsync(Ct));
        }

        // Ebeveyn sınırı sonradan konuldu: kayıt durur ama şeritte görünmez.
        await using var check = database.CreateContext();
        var limited = new PlaybackProgressService(check, new FixedCurrentUser(user), Options.Create(new PlaybackOptions()), new FixedTimeProvider(Now),
            TestAccess.For(check, user, new AccessProfile([AppRoles.User], 16, false)));
        Assert.Empty(await limited.GetContinueWatchingAsync(Ct));
    }

    private static async Task<List<string>> TitlesAsync(MediaAccess access) =>
        (await (await access.ItemsAsync(Ct)).Select(item => item.Title).ToListAsync(Ct)).Order(StringComparer.Ordinal).ToList();

    private static async Task<Guid> RatingAsync(MediaManager.Infrastructure.Persistence.MediaDbContext context, string code) =>
        await context.ContentRatings.Where(r => r.Code == code).Select(r => r.Id).SingleAsync(Ct);

    private static async Task<Guid> AddExtraAsync(TestDatabase database, Seed seed, string title, string parentTitle, string? ownRating = null)
    {
        await using var context = database.CreateContext();
        var parent = await context.MediaItems.Include(i => i.Files).SingleAsync(i => i.Title == parentTitle, Ct);
        var extra = new Video(seed.Movies, title, Now);
        extra.MarkAsExtra(parent.Id, ExtraType.Trailer, Now);
        extra.AddFile(parent.Files.Single().LibraryFolderId, $@"{parentTitle}\Trailers\{title}.mkv", 1, Now);
        if (ownRating is not null)
        {
            extra.SetContentRating(await RatingAsync(context, ownRating), Now);
        }

        context.MediaItems.Add(extra);
        await context.SaveChangesAsync(Ct);
        return extra.Id;
    }

    private static async Task GrantAsync(TestDatabase database, Guid userId, Guid libraryId)
    {
        await using var context = database.CreateContext();
        context.UserLibraryAccess.Add(new Domain.Accounts.UserLibraryAccess(userId, libraryId, Now));
        await context.SaveChangesAsync(Ct);
    }

    /// <summary>
    /// "Filmler" (D:\Filmler): 7+, 13+, 18+ ve derecesiz birer film. "Ev Videoları" (D:\Ev): derecesiz bir video.
    /// </summary>
    private static async Task<Seed> SeedAsync(TestDatabase database)
    {
        await using var context = database.CreateContext();
        var movies = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        var moviesFolder = movies.AddFolder(@"D:\Filmler", Now);
        moviesFolder.UpdateStatus(SourceStatus.Online, Now);
        var homeVideos = MediaLibrary.Create("Ev Videoları", LibraryKind.Videos, Now);
        var homeFolder = homeVideos.AddFolder(@"D:\Ev", Now);
        context.MediaLibraries.AddRange(movies, homeVideos);

        Movie Add(string title, string? rating)
        {
            var movie = new Movie(movies.Id, title, 2020, Now);
            movie.AddFile(moviesFolder.Id, $"{title}.mkv", 1, Now);
            if (rating is not null)
            {
                movie.SetContentRating(context.ContentRatings.Single(r => r.Code == rating).Id, Now);
            }

            context.MediaItems.Add(movie);
            return movie;
        }

        Add("Film 7", "7+");
        Add("Film 13", "13+");
        var adult = Add("Film 18", "18+");
        Add("Film derecesiz", null);
        var homeVideo = new Movie(homeVideos.Id, "Doğum günü", 2024, Now);
        homeVideo.AddFile(homeFolder.Id, "Doğum günü.mp4", 1, Now);
        context.MediaItems.Add(homeVideo);
        await context.SaveChangesAsync(Ct);

        return new Seed(movies.Id, homeVideos.Id, adult.Id, homeVideo.Id,
            ["Film 7", "Film 13", "Film 18", "Film derecesiz", "Doğum günü"]);
    }

    private sealed record Seed(Guid Movies, Guid HomeVideos, Guid Adult, Guid HomeVideo, string[] AllTitles);
}
