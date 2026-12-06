using MediaManager.Application.Media;
using MediaManager.Application.Playback;
using MediaManager.Application.Security;
using MediaManager.Application.Users;
using MediaManager.Domain.Accounts;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Playback;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;

namespace MediaManager.Application.Tests.Playback;

/// <summary>Favoriler, izleme listesi ve izleme geçmişi (İB 9.2): sıra, bağımsızlık ve erişim/ebeveyn filtresi.</summary>
public sealed class UserListServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Lists_are_independent_and_newest_first()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var user = await database.CreateUserAsync();

        await using (var context = database.CreateContext())
        {
            Assert.True(await Service(context, user, TestAccess.Administrator(context, user), Now).SetAsync(seed.Family, UserListKind.Favorites, true, Ct));
            Assert.True(await Service(context, user, TestAccess.Administrator(context, user), Now.AddMinutes(1)).SetAsync(seed.Adult, UserListKind.Favorites, true, Ct));
            Assert.True(await Service(context, user, TestAccess.Administrator(context, user), Now.AddMinutes(2)).SetAsync(seed.Family, UserListKind.Watchlist, true, Ct));
            // Tekrar eklemek sırayı değiştirmez.
            Assert.True(await Service(context, user, TestAccess.Administrator(context, user), Now.AddMinutes(3)).SetAsync(seed.Family, UserListKind.Favorites, true, Ct));
        }

        await using (var context = database.CreateContext())
        {
            var service = Service(context, user, TestAccess.Administrator(context, user), Now);
            Assert.Equal(["Yetişkin", "Aile"], (await service.GetAsync(UserListKind.Favorites, Ct)).Select(c => c.Title));
            Assert.Equal(["Aile"], (await service.GetAsync(UserListKind.Watchlist, Ct)).Select(c => c.Title));

            Assert.True(await service.SetAsync(seed.Family, UserListKind.Favorites, false, Ct));
            Assert.Equal(["Yetişkin"], (await service.GetAsync(UserListKind.Favorites, Ct)).Select(c => c.Title));
            Assert.Equal(["Aile"], (await service.GetAsync(UserListKind.Watchlist, Ct)).Select(c => c.Title));
        }

        // Başka kullanıcının listesi boştur.
        var other = await database.CreateUserAsync();
        await using (var context = database.CreateContext())
        {
            Assert.Empty(await Service(context, other, TestAccess.Administrator(context, other), Now).GetAsync(UserListKind.Favorites, Ct));
        }
    }

    [Fact]
    public async Task Hidden_items_cannot_be_added_and_are_not_listed()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var child = await database.CreateUserAsync();
        await using (var grant = database.CreateContext())
        {
            grant.UserLibraryAccess.Add(new UserLibraryAccess(child, seed.Library, Now));
            // Erişim kısıtlanmadan önce eklenmiş bir yetişkin içeriği.
            var data = new UserItemData(child, seed.Adult);
            data.SetFavorite(true, Now);
            data.ReportProgress(TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(60), new WatchThresholds(0.05, 0.9), Now);
            grant.UserItemData.Add(data);
            await grant.SaveChangesAsync(Ct);
        }

        await using var context = database.CreateContext();
        var access = TestAccess.For(context, child, new AccessProfile([AppRoles.Child], 13, false));
        var service = Service(context, child, access, Now);

        Assert.False(await service.SetAsync(seed.Adult, UserListKind.Watchlist, true, Ct));
        Assert.False(await service.SetAsync(Guid.CreateVersion7(), UserListKind.Favorites, true, Ct));
        Assert.True(await service.SetAsync(seed.Family, UserListKind.Favorites, true, Ct));
        Assert.Equal(["Aile"], (await service.GetAsync(UserListKind.Favorites, Ct)).Select(c => c.Title));
        Assert.Empty((await service.GetHistoryAsync(1, Ct)).Entries);
    }

    [Fact]
    public async Task History_lists_started_and_watched_items_most_recent_first()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var user = await database.CreateUserAsync();
        var thresholds = new WatchThresholds(0.05, 0.9);
        await using (var context = database.CreateContext())
        {
            var watched = new UserItemData(user, seed.Family);
            watched.ReportProgress(TimeSpan.FromMinutes(59), TimeSpan.FromMinutes(60), thresholds, Now);
            var started = new UserItemData(user, seed.Adult);
            started.ReportProgress(TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(60), thresholds, Now.AddHours(1));
            var onlyFavorite = new UserItemData(user, seed.Other);
            onlyFavorite.SetFavorite(true, Now);
            context.UserItemData.AddRange(watched, started, onlyFavorite);
            await context.SaveChangesAsync(Ct);
        }

        await using (var context = database.CreateContext())
        {
            var history = await Service(context, user, TestAccess.Administrator(context, user), Now).GetHistoryAsync(5, Ct);

            Assert.Equal((1, 1), (history.Page, history.PageCount));
            Assert.Equal([("Yetişkin", false), ("Aile", true)], history.Entries.Select(e => (e.Card.Title, e.IsPlayed)));
        }
    }

    private static UserListService Service(MediaDbContext context, Guid userId, MediaAccess access, DateTime now) =>
        new(context, new FixedCurrentUser(userId), access, new MediaQueries(context, access), new FixedTimeProvider(now));

    private sealed record Seed(Guid Library, Guid Family, Guid Adult, Guid Other);

    private static async Task<Seed> SeedAsync(TestDatabase database)
    {
        await using var context = database.CreateContext();
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        var family = new Movie(library.Id, "Aile", 2010, Now);
        family.SetContentRating(context.ContentRatings.Single(r => r.Code == "7+").Id, Now);
        var adult = new Movie(library.Id, "Yetişkin", 2011, Now);
        adult.SetContentRating(context.ContentRatings.Single(r => r.Code == "18+").Id, Now);
        var other = new Movie(library.Id, "Diğer", 2012, Now);
        context.MediaLibraries.Add(library);
        context.MediaItems.AddRange(family, adult, other);
        await context.SaveChangesAsync(Ct);
        return new Seed(library.Id, family.Id, adult.Id, other.Id);
    }
}
