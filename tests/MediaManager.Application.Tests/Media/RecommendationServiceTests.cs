using MediaManager.Application.Media;
using MediaManager.Application.Security;
using MediaManager.Application.Users;
using MediaManager.Domain.Accounts;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using MediaManager.Domain.Playback;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;

namespace MediaManager.Application.Tests.Media;

/// <summary>Yerel öneriler (İB 9.4): tür profili, başlanmış içeriklerin dışlanması, erişim filtresi.</summary>
public sealed class RecommendationServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
    private static readonly WatchThresholds Thresholds = new(0.05, 0.9);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_watch_history_there_are_no_recommendations()
    {
        using var database = await TestDatabase.CreateAsync();
        await SeedAsync(database);
        var user = await database.CreateUserAsync();

        await using var context = database.CreateContext();
        Assert.Empty(await Service(context, user, TestAccess.Administrator(context, user)).GetForYouAsync(20, Ct));
    }

    [Fact]
    public async Task Unstarted_titles_in_the_users_genres_are_ranked_by_genre_weight_then_newest()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var user = await database.CreateUserAsync();
        await EngageAsync(database, user, seed);

        await using var context = database.CreateContext();
        var titles = (await Service(context, user, TestAccess.Administrator(context, user)).GetForYouAsync(20, Ct)).Select(c => c.Title).ToList();

        // Dram 3 (izlenen film, favori film, bölümü izlenen dizi), Komedi 1. Korku profilde yok; başlanmış içerikler dışarıda.
        Assert.Equal(["Dram Komedi", "Yeni Dram Dizisi", "Yetişkin Dram", "Dram"], titles);
    }

    [Fact]
    public async Task Recommendations_follow_age_limits()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var child = await database.CreateUserAsync();
        await using (var grant = database.CreateContext())
        {
            grant.UserLibraryAccess.Add(new UserLibraryAccess(child, seed.Library, Now));
            await grant.SaveChangesAsync(Ct);
        }

        await EngageAsync(database, child, seed);

        await using var context = database.CreateContext();
        var access = TestAccess.For(context, child, new AccessProfile([AppRoles.Child], 13, false));
        var titles = (await Service(context, child, access).GetForYouAsync(20, Ct)).Select(c => c.Title);

        Assert.DoesNotContain("Yetişkin Dram", titles);
        Assert.Contains("Dram Komedi", titles);
    }

    private static RecommendationService Service(MediaDbContext context, Guid userId, MediaAccess access) =>
        new(context, new FixedCurrentUser(userId), access, new MediaQueries(context, access));

    private static async Task EngageAsync(TestDatabase database, Guid userId, Seed seed)
    {
        await using var context = database.CreateContext();
        var watched = new UserItemData(userId, seed.Watched);
        watched.ReportProgress(TimeSpan.FromMinutes(59), TimeSpan.FromMinutes(60), Thresholds, Now);
        var favorite = new UserItemData(userId, seed.Favorite);
        favorite.SetFavorite(true, Now);
        var started = new UserItemData(userId, seed.Started);
        started.ReportProgress(TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(60), Thresholds, Now);
        var episode = new UserItemData(userId, seed.WatchedEpisode);
        episode.ReportProgress(TimeSpan.FromMinutes(59), TimeSpan.FromMinutes(60), Thresholds, Now);
        context.UserItemData.AddRange(watched, favorite, started, episode);
        await context.SaveChangesAsync(Ct);
    }

    private sealed record Seed(Guid Library, Guid Watched, Guid Favorite, Guid Started, Guid WatchedEpisode);

    private static async Task<Seed> SeedAsync(TestDatabase database)
    {
        await using var context = database.CreateContext();
        var family = context.ContentRatings.Single(r => r.Code == "7+").Id;
        var adult = context.ContentRatings.Single(r => r.Code == "18+").Id;
        var drama = new Genre("Dram");
        var comedy = new Genre("Komedi");
        var horror = new Genre("Korku");
        var library = MediaLibrary.Create("Karışık", LibraryKind.Movies, Now);
        var day = 0;

        Movie Movie(string title, Guid rating, params Genre[] genres)
        {
            var movie = new Movie(library.Id, title, 2020, Now.AddDays(day++));
            movie.SetContentRating(rating, Now);
            movie.SetGenres(genres, Now);
            context.MediaItems.Add(movie);
            return movie;
        }

        var watched = Movie("İzlenen", family, drama, comedy);
        var favorite = Movie("Favori", family, drama);
        var started = Movie("Yarım Kalan", family, drama);
        Movie("Dram Komedi", family, comedy, drama);
        Movie("Dram", family, drama);
        Movie("Korku", family, horror);
        Movie("Yetişkin Dram", adult, drama);

        var oldSeries = new Series(library.Id, "İzlenen Dizi", 2019, Now.AddDays(day++));
        oldSeries.SetContentRating(family, Now);
        oldSeries.SetGenres([drama], Now);
        var season = new Season(library.Id, oldSeries.Id, 1, Now);
        var watchedEpisode = new Episode(library.Id, oldSeries.Id, season.Id, 1, null, null, null, Now);
        var newSeries = new Series(library.Id, "Yeni Dram Dizisi", 2021, Now.AddDays(day++));
        newSeries.SetContentRating(family, Now);
        newSeries.SetGenres([drama], Now);

        context.MediaLibraries.Add(library);
        context.MediaItems.AddRange(oldSeries, season, watchedEpisode, newSeries);
        await context.SaveChangesAsync(Ct);
        return new Seed(library.Id, watched.Id, favorite.Id, started.Id, watchedEpisode.Id);
    }
}
