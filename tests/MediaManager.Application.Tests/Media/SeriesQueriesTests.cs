using MediaManager.Application.Media;
using MediaManager.Application.Playback;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Playback;
using MediaManager.Testing;

namespace MediaManager.Application.Tests.Media;

/// <summary>Dizi sayfası ve dizi kartları (İB 6.4a).</summary>
public sealed class SeriesQueriesTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Series_page_lists_seasons_with_specials_last_and_episodes_with_watch_state()
    {
        using var database = await TestDatabase.CreateAsync();
        var userId = await database.CreateUserAsync();
        var seed = await SeedAsync(database, userId);

        await using var context = database.CreateContext();
        var queries = new MediaQueries(context, TestAccess.Administrator(context, userId));
        var details = await queries.GetSeriesAsync(seed.SeriesId, null, Ct);

        Assert.NotNull(details);
        Assert.Equal([1, 2, 0], details.Seasons.Select(s => s.Number));
        Assert.Equal(1, details.SelectedSeason!.Number);
        Assert.Equal(
            new (int?, bool, int?)[] { (1, true, null), (2, false, 50), (3, false, null) },
            details.Episodes.Select(e => (e.Number, e.IsPlayed, e.ProgressPercent)));
        Assert.Equal(seed.FirstEpisodeId, details.ImageItemId);

        var specials = await queries.GetSeriesAsync(seed.SeriesId, 0, Ct);
        Assert.Equal(0, specials!.SelectedSeason!.Number);
        Assert.Single(specials.Episodes);
        Assert.Equal(1, (await queries.GetSeriesAsync(seed.SeriesId, 9, Ct))!.SelectedSeason!.Number);
        Assert.Null(await queries.GetSeriesAsync(seed.FirstEpisodeId, null, Ct));
    }

    [Fact]
    public async Task Library_lists_only_series_with_the_first_episode_image_and_online_state()
    {
        using var database = await TestDatabase.CreateAsync();
        var userId = await database.CreateUserAsync();
        var seed = await SeedAsync(database, userId);

        await using var context = database.CreateContext();
        var card = Assert.Single(await new MediaQueries(context, TestAccess.Administrator(context, userId)).GetLibraryItemsAsync(seed.LibraryId, Ct));

        Assert.Equal((seed.SeriesId, MediaItemKind.Series, seed.FirstEpisodeId, 1, false), (card.Id, card.Kind, card.ImageItemId, card.PosterVersion, card.IsOffline));
    }

    /// <summary>
    /// "Dizi": 1. sezon (3 bölüm; 1 izlendi, 2 yarıda, 1. bölümün posteri var), 2. sezon (1 bölüm), özel bölümler (1 bölüm).
    /// </summary>
    private static async Task<Seed> SeedAsync(TestDatabase database, Guid userId)
    {
        var library = MediaLibrary.Create("Diziler", LibraryKind.TvShows, Now);
        var folder = library.AddFolder(@"D:\Diziler", Now);
        folder.UpdateStatus(SourceStatus.Online, Now);
        var series = new Series(library.Id, "Dizi", 2015, Now);
        var one = new Season(library.Id, series.Id, 1, Now);
        var two = new Season(library.Id, series.Id, 2, Now);
        var specials = new Season(library.Id, series.Id, Season.Specials, Now);
        var items = new List<MediaItem> { series, one, two, specials };

        Episode AddEpisode(Season season, int number)
        {
            var episode = new Episode(library.Id, series.Id, season.Id, number, null, null, null, Now);
            var file = episode.AddFile(folder.Id, $@"Dizi\S{season.IndexNumber:00}E{number:00}.mkv", 1, Now);
            file.RecordProbe("matroska,webm", TimeSpan.FromMinutes(40), null, [], Now);
            items.Add(episode);
            return episode;
        }

        var first = AddEpisode(one, 1);
        var second = AddEpisode(one, 2);
        AddEpisode(one, 3);
        AddEpisode(two, 1);
        AddEpisode(specials, 1);

        var thresholds = new PlaybackOptions().ToThresholds();
        var played = new UserItemData(userId, first.Id);
        played.ReportProgress(TimeSpan.FromMinutes(39), TimeSpan.FromMinutes(40), thresholds, Now);
        var half = new UserItemData(userId, second.Id);
        half.ReportProgress(TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(40), thresholds, Now);

        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        context.MediaItems.AddRange(items);
        context.UserItemData.AddRange(played, half);
        context.Artworks.Add(Artwork.Create(first.Id, ArtworkType.Poster, ArtworkSource.User, @"artwork\p.webp", 600, 900, Now));
        await context.SaveChangesAsync(Ct);
        return new Seed(library.Id, series.Id, first.Id);
    }

    private sealed record Seed(Guid LibraryId, Guid SeriesId, Guid FirstEpisodeId);
}
