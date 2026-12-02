using MediaManager.Application.Playback;
using MediaManager.Application.Security;
using MediaManager.Application.Users;
using MediaManager.Domain.Accounts;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Playback;
using MediaManager.Testing;
using Microsoft.Extensions.Options;

namespace MediaManager.Application.Tests.Playback;

/// <summary>"Sıradaki" şeridi, dizi sayfası oynatma düğmesi ve Devam Et bölüm etiketleri (İB 6.4b).</summary>
public sealed class NextUpTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Length = TimeSpan.FromMinutes(40);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unwatched_series_starts_at_the_first_episode_and_is_not_in_next_up()
    {
        using var database = await TestDatabase.CreateAsync();
        var userId = await database.CreateUserAsync();
        var seed = await SeedSeriesAsync(database, "Dizi", 2015);

        await using var context = database.CreateContext();
        var service = Service(context, userId);

        Assert.Empty(await service.GetNextUpAsync(Ct));
        var start = await service.GetNextEpisodeAsync(seed.SeriesId, Ct);
        Assert.Equal((seed.Episodes[0], NextEpisodeKind.Start), (start!.EpisodeId, start.Kind));
    }

    [Fact]
    public async Task After_an_episode_is_watched_the_next_one_is_suggested()
    {
        using var database = await TestDatabase.CreateAsync();
        var userId = await database.CreateUserAsync();
        var seed = await SeedSeriesAsync(database, "Dizi", 2015);
        await WatchAsync(database, userId, seed.Episodes[0], Length, Now);

        await using var context = database.CreateContext();
        var service = Service(context, userId);

        var next = Assert.Single(await service.GetNextUpAsync(Ct));
        Assert.Equal((seed.Episodes[1], NextEpisodeKind.Next, "Dizi", 1, 2), (next.EpisodeId, next.Kind, next.Episode.SeriesTitle, next.Episode.SeasonNumber, next.Episode.Number));
        Assert.Equal(seed.Episodes[1], (await service.GetNextEpisodeAsync(seed.SeriesId, Ct))!.EpisodeId);
    }

    [Fact]
    public async Task Episode_in_progress_is_resumed_and_shown_in_continue_watching_with_its_series()
    {
        using var database = await TestDatabase.CreateAsync();
        var userId = await database.CreateUserAsync();
        var seed = await SeedSeriesAsync(database, "Dizi", 2015);
        await WatchAsync(database, userId, seed.Episodes[0], Length, Now.AddHours(-1));
        await WatchAsync(database, userId, seed.Episodes[1], TimeSpan.FromMinutes(10), Now);

        await using var context = database.CreateContext();
        var service = Service(context, userId);

        Assert.Empty(await service.GetNextUpAsync(Ct));
        var resume = await service.GetNextEpisodeAsync(seed.SeriesId, Ct);
        Assert.Equal((seed.Episodes[1], NextEpisodeKind.Resume), (resume!.EpisodeId, resume.Kind));
        var card = Assert.Single(await service.GetContinueWatchingAsync(Ct));
        Assert.Equal(("Dizi", 1, 2), (card.Episode!.SeriesTitle, card.Episode.SeasonNumber, card.Episode.Number));
    }

    [Fact]
    public async Task Next_season_follows_and_specials_are_skipped_once_regular_episodes_are_watched()
    {
        using var database = await TestDatabase.CreateAsync();
        var userId = await database.CreateUserAsync();
        var seed = await SeedSeriesAsync(database, "Dizi", 2015);
        await WatchAsync(database, userId, seed.Episodes[0], Length, Now);
        await WatchAsync(database, userId, seed.Episodes[1], Length, Now);

        await using (var context = database.CreateContext())
        {
            var next = await Service(context, userId).GetNextEpisodeAsync(seed.SeriesId, Ct);
            Assert.Equal((seed.Episodes[2], 2, 1), (next!.EpisodeId, next.Episode.SeasonNumber, next.Episode.Number));
        }

        await WatchAsync(database, userId, seed.Episodes[2], Length, Now);
        await using (var context = database.CreateContext())
        {
            var service = Service(context, userId);
            Assert.Null(await service.GetNextEpisodeAsync(seed.SeriesId, Ct));
            Assert.Empty(await service.GetNextUpAsync(Ct));
        }
    }

    [Fact]
    public async Task Next_up_lists_the_most_recently_watched_series_first_and_hides_inaccessible_ones()
    {
        using var database = await TestDatabase.CreateAsync();
        var userId = await database.CreateUserAsync();
        var older = await SeedSeriesAsync(database, "Eski", 2010);
        var newer = await SeedSeriesAsync(database, "Yeni", 2020);
        var adult = await SeedSeriesAsync(database, "Yetişkin", 2021, rating: "18+");
        await WatchAsync(database, userId, older.Episodes[0], Length, Now.AddDays(-2));
        await WatchAsync(database, userId, newer.Episodes[0], Length, Now.AddDays(-1));
        await WatchAsync(database, userId, adult.Episodes[0], Length, Now);
        await using (var grant = database.CreateContext())
        {
            grant.UserLibraryAccess.AddRange(new[] { older, newer, adult }.Select(s => new UserLibraryAccess(userId, s.LibraryId, Now)));
            await grant.SaveChangesAsync(Ct);
        }

        await using var context = database.CreateContext();
        var admin = Service(context, userId);
        Assert.Equal(["Yetişkin", "Yeni", "Eski"], (await admin.GetNextUpAsync(Ct)).Select(n => n.Episode.SeriesTitle));

        var child = new PlaybackProgressService(context, new FixedCurrentUser(userId), Options.Create(new PlaybackOptions()), new FixedTimeProvider(Now),
            TestAccess.For(context, userId, new AccessProfile([AppRoles.Child], 13, false)));
        Assert.Equal(["Yeni", "Eski"], (await child.GetNextUpAsync(Ct)).Select(n => n.Episode.SeriesTitle));
        Assert.Null(await child.GetNextEpisodeAsync(adult.SeriesId, Ct));
    }

    private static PlaybackProgressService Service(Infrastructure.Persistence.MediaDbContext context, Guid userId) =>
        new(context, new FixedCurrentUser(userId), Options.Create(new PlaybackOptions()), new FixedTimeProvider(Now), TestAccess.Administrator(context, userId));

    private static async Task WatchAsync(TestDatabase database, Guid userId, Guid episodeId, TimeSpan position, DateTime at)
    {
        await using var context = database.CreateContext();
        var data = context.UserItemData.SingleOrDefault(d => d.UserId == userId && d.MediaItemId == episodeId);
        if (data is null)
        {
            data = new UserItemData(userId, episodeId);
            context.UserItemData.Add(data);
        }

        data.ReportProgress(position, Length, new PlaybackOptions().ToThresholds(), at);
        await context.SaveChangesAsync(Ct);
    }

    /// <summary>Kendi kütüphanesinde dizi: 1. sezon (2 bölüm), 2. sezon (1 bölüm), özel bölümler (1 bölüm). Bölümler izleme sırasıyla.</summary>
    private static async Task<SeriesSeed> SeedSeriesAsync(TestDatabase database, string title, int year, string? rating = null)
    {
        await using var context = database.CreateContext();
        var library = MediaLibrary.Create($"Diziler {title}", LibraryKind.TvShows, Now);
        var folder = library.AddFolder($@"D:\{title}", Now);
        folder.UpdateStatus(SourceStatus.Online, Now);
        var series = new Series(library.Id, title, year, Now);
        if (rating is not null)
        {
            series.SetContentRating(context.ContentRatings.Single(r => r.Code == rating).Id, Now);
        }

        var one = new Season(library.Id, series.Id, 1, Now);
        var two = new Season(library.Id, series.Id, 2, Now);
        var specials = new Season(library.Id, series.Id, Season.Specials, Now);
        var items = new List<MediaItem> { series, one, two, specials };
        var episodes = new List<Guid>();
        foreach (var (season, number) in new[] { (one, 1), (one, 2), (two, 1), (specials, 1) })
        {
            var episode = new Episode(library.Id, series.Id, season.Id, number, null, null, null, Now);
            episode.AddFile(folder.Id, $"S{season.IndexNumber:00}E{number:00}.mkv", 1, Now)
                .RecordProbe("matroska,webm", Length, null, [], Now);
            items.Add(episode);
            episodes.Add(episode.Id);
        }

        context.MediaLibraries.Add(library);
        context.MediaItems.AddRange(items);
        await context.SaveChangesAsync(Ct);
        return new SeriesSeed(library.Id, series.Id, episodes);
    }

    [Fact]
    public async Task Following_episode_is_the_next_in_season_order_and_specials_have_none()
    {
        using var database = await TestDatabase.CreateAsync();
        var userId = await database.CreateUserAsync();
        var seed = await SeedSeriesAsync(database, "Dizi", 2020);
        await using var context = database.CreateContext();
        var service = Service(context, userId);

        // Bölümler: S01E01, S01E02, S02E01, özel bölüm.
        Assert.Equal(seed.Episodes[1], (await service.GetFollowingEpisodeAsync(seed.Episodes[0], Ct))!.EpisodeId);
        var crossSeason = (await service.GetFollowingEpisodeAsync(seed.Episodes[1], Ct))!;
        Assert.Equal((seed.Episodes[2], 2, (int?)1), (crossSeason.EpisodeId, crossSeason.Episode.SeasonNumber, crossSeason.Episode.Number));
        Assert.Null(await service.GetFollowingEpisodeAsync(seed.Episodes[2], Ct));
        Assert.Null(await service.GetFollowingEpisodeAsync(seed.Episodes[3], Ct));
        Assert.Null(await service.GetFollowingEpisodeAsync(seed.SeriesId, Ct));
    }

    private sealed record SeriesSeed(Guid LibraryId, Guid SeriesId, IReadOnlyList<Guid> Episodes);
}
