using MediaManager.Application.Scanning;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Application.Tests.Scanning;

/// <summary>TV Shows kütüphanesi taraması (İB 6.4a): dizi, sezon ve bölüm kayıtları.</summary>
public sealed class TvScannerTests
{
    private const string TvFolder = @"D:\Diziler";
    private const string SecondFolder = @"E:\Diziler";
    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Episodes_are_grouped_into_one_series_and_its_seasons()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, TvFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(TvFolder, @"Dizi (2015)\Season 01\Dizi S01E01.mkv")
            .AddFile(TvFolder, @"Dizi (2015)\Season 01\Dizi S01E02.mkv")
            .AddFile(TvFolder, @"Dizi (2015)\Season 01\Dizi S01E03-E04.mkv")
            .AddFile(TvFolder, @"Dizi (2015)\Season 02\Dizi S02E01 - Yeni Başlangıç.mkv")
            .AddFile(TvFolder, @"Dizi (2015)\Specials\Dizi S00E01.mkv");

        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal((5, 5), (summary.FilesSeen, summary.Added));
        await using var context = database.CreateContext();
        var series = await context.MediaItems.OfType<Series>().SingleAsync(Ct);
        Assert.Equal(("Dizi", 2015), (series.Title, series.Year));
        var seasons = await context.MediaItems.OfType<Season>().ToListAsync(Ct);
        Assert.Equal([0, 1, 2], seasons.Select(s => s.IndexNumber!.Value).Order());
        Assert.All(seasons, season => Assert.Equal((series.Id, series.Id), (season.ParentId!.Value, season.SeriesId!.Value)));

        var episodes = await context.MediaItems.OfType<Episode>().Include(e => e.Files).ToListAsync(Ct);
        Assert.Equal(5, episodes.Count);
        Assert.All(episodes, episode => Assert.Equal(series.Id, episode.SeriesId));
        var seasonOne = seasons.Single(s => s.IndexNumber == 1).Id;
        Assert.Equal(
            new (int?, int?)[] { (1, null), (2, null), (3, 4) },
            episodes.Where(e => e.ParentId == seasonOne).OrderBy(e => e.IndexNumber).Select(e => (e.IndexNumber, e.IndexNumberEnd)));
        Assert.Equal("Yeni Başlangıç", episodes.Single(e => e.ParentId == seasons.Single(s => s.IndexNumber == 2).Id).Title);
        Assert.Equal(string.Empty, episodes.Single(e => e.ParentId == seasonOne && e.IndexNumber == 1).Title);
    }

    [Fact]
    public async Task Air_date_episodes_go_to_the_season_of_their_year()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, TvFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(TvFolder, @"Günlük Haber\Günlük Haber 2024-01-15.mkv")
            .AddFile(TvFolder, @"Günlük Haber\Günlük Haber 2024-01-16.mkv")
            .AddFile(TvFolder, @"Günlük Haber\Günlük Haber 2025-02-01.mkv");

        await ScanAsync(database, fileSystem, libraryId);

        await using var context = database.CreateContext();
        var seasons = await context.MediaItems.OfType<Season>().ToDictionaryAsync(s => s.IndexNumber!.Value, s => s.Id, Ct);
        Assert.Equal([2024, 2025], seasons.Keys.Order());
        var dates = await context.MediaItems.OfType<Episode>().Where(e => e.ParentId == seasons[2024]).Select(e => e.PremiereDate).ToListAsync(Ct);
        Assert.Equal([new DateOnly(2024, 1, 15), new DateOnly(2024, 1, 16)], dates.Select(d => d!.Value).Order());
    }

    [Fact]
    public async Task Series_spread_over_two_folders_is_one_series_and_a_second_copy_of_an_episode_is_reported()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, TvFolder, SecondFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(TvFolder, @"Dizi (2015)\Season 01\Dizi S01E01.mkv")
            .AddFile(SecondFolder, @"Dizi (2015)\Season 02\Dizi S02E01.mkv")
            .AddFile(SecondFolder, @"Dizi (2015)\Season 01\Dizi S01E01.mkv");

        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal((3, 1), (summary.Added, summary.Issues));
        await using var context = database.CreateContext();
        Assert.Equal(1, await context.MediaItems.CountAsync(i => i.Kind == MediaItemKind.Series, Ct));
        Assert.Equal(2, await context.MediaItems.CountAsync(i => i.Kind == MediaItemKind.Season, Ct));
        Assert.Equal(2, await context.MediaItems.CountAsync(i => i.Kind == MediaItemKind.Episode, Ct));
        Assert.Equal(ScanIssueCode.Duplicate, (await context.ScanIssues.SingleAsync(Ct)).Code);
    }

    [Fact]
    public async Task New_episode_joins_the_existing_season_on_rescan()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, TvFolder);
        var fileSystem = new FakeMediaFileSystem().AddFile(TvFolder, @"Dizi\Season 01\Dizi S01E01.mkv");
        await ScanAsync(database, fileSystem, libraryId);

        fileSystem.AddFile(TvFolder, @"Dizi\Season 01\Dizi S01E02.mkv");
        await ScanAsync(database, fileSystem, libraryId);

        await using var context = database.CreateContext();
        Assert.Equal(1, await context.MediaItems.CountAsync(i => i.Kind == MediaItemKind.Season, Ct));
        Assert.Equal(2, await context.MediaItems.CountAsync(i => i.Kind == MediaItemKind.Episode, Ct));
    }

    [Fact]
    public async Task Series_extras_belong_to_the_series_and_unrecognized_files_are_unmatched()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, TvFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(TvFolder, @"Dizi (2015)\Season 01\Dizi S01E01.mkv")
            .AddFile(TvFolder, @"Dizi (2015)\Trailers\Fragman.mkv")
            .AddFile(TvFolder, @"Dizi (2015)\Season 01\Extras\Kamera Arkası.mkv")
            .AddFile(TvFolder, @"Dizi 01.mkv");

        await ScanAsync(database, fileSystem, libraryId);

        await using var context = database.CreateContext();
        var series = await context.MediaItems.SingleAsync(i => i.Kind == MediaItemKind.Series, Ct);
        var extras = await context.MediaItems.Where(i => i.ExtraType != null).ToListAsync(Ct);
        Assert.Equal(2, extras.Count);
        Assert.All(extras, extra => Assert.Equal(series.Id, extra.ParentId));
        var unmatched = await context.MediaItems.SingleAsync(i => i.IsUnmatched, Ct);
        Assert.Equal(MediaItemKind.Video, unmatched.Kind);
    }

    private static async Task<Guid> CreateLibraryAsync(TestDatabase database, params string[] folders)
    {
        var library = MediaLibrary.Create($"Diziler {Guid.NewGuid():N}", LibraryKind.TvShows, Now);
        foreach (var folder in folders)
        {
            library.AddFolder(folder, Now);
        }

        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        await context.SaveChangesAsync(Ct);
        return library.Id;
    }

    private static async Task<ScanSummary> ScanAsync(TestDatabase database, FakeMediaFileSystem fileSystem, Guid libraryId)
    {
        await using var context = database.CreateContext();
        var scanner = new LibraryScanner(context, fileSystem, new PassThroughWriteGate(), new FixedTimeProvider(Now), TestServices.Metadata(context, fileSystem, Now), NullLogger<LibraryScanner>.Instance);
        return await scanner.ScanAsync(libraryId, null, new RecordingProgress(), Ct);
    }
}
