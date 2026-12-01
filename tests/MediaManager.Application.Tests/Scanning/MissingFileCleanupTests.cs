using MediaManager.Application.Jobs;
using MediaManager.Application.Scanning;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;
using MediaManager.Domain.Playback;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediaManager.Application.Tests.Scanning;

/// <summary>30 günlük kayıp dosya temizliği (İB 6.3b; Phase 6 kabul kriteri 4, zaman taklitli).</summary>
public sealed class MissingFileCleanupTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Files_missing_longer_than_retention_are_deleted_with_items_left_without_files()
    {
        using var database = await TestDatabase.CreateAsync();
        var userId = await database.CreateUserAsync();
        var seed = await SeedAsync(database, userId);

        var result = await RunAsync(database);

        Assert.Equal(new MissingCleanupResult(Files: 3, Items: 2), result);
        await using var context = database.CreateContext();
        var titles = (await context.MediaItems.Select(i => i.Title).ToListAsync(Ct)).Order(StringComparer.Ordinal);
        // Süresi dolan tek dosyalı film, fragmanı (kendi dosyası da kayıp) ve izleme verisiyle gider; iki sürümlü filmin yalnızca
        // kayıp sürümü gider.
        Assert.Equal(new[] { "İki sürüm", "Yakında kayboldu" }.Order(StringComparer.Ordinal), titles);
        Assert.Equal(["iki.mkv"], await context.MediaFiles.Where(f => f.MediaItemId == seed.TwoVersions).Select(f => f.RelativePath).ToListAsync(Ct));
        Assert.Equal(0, await context.UserItemData.CountAsync(Ct));
    }

    [Fact]
    public async Task Nothing_happens_before_retention_ends_and_job_reports_counts()
    {
        using var database = await TestDatabase.CreateAsync();
        var userId = await database.CreateUserAsync();
        await SeedAsync(database, userId);

        Assert.Equal(new MissingCleanupResult(0, 0), await RunAsync(database, Now.AddDays(-20)));

        await using var context = database.CreateContext();
        var handler = new MaintenanceJobHandler(Cleanup(context, Now), new Application.Metadata.OrphanMetadataCleanup(context, new PassThroughWriteGate()));
        var progress = new RecordingProgress();
        await handler.ExecuteAsync(BackgroundJob.Create(JobKind.Maintenance, JobPriority.Low, Now, null), progress, Ct);
        Assert.Equal(JobMessage.Of(JobMessageKind.MissingFilesRemoved, 3, 2), progress.Reports.Single().Message);
    }

    /// <summary>İB 6.4a: bölümleri giden sezon silinir; dizinin başka sezonu kaldıysa dizi kalır, hiç bölümü kalmayan dizi gider.</summary>
    [Fact]
    public async Task Seasons_and_series_without_episodes_are_removed_with_their_last_episode()
    {
        using var database = await TestDatabase.CreateAsync();
        var library = MediaLibrary.Create("Diziler", LibraryKind.TvShows, Now.AddDays(-60));
        var folder = library.AddFolder(@"D:\Diziler", Now.AddDays(-60));
        var kept = new Series(library.Id, "Kalan", 2015, Now);
        var keptOne = new Season(library.Id, kept.Id, 1, Now);
        var keptTwo = new Season(library.Id, kept.Id, 2, Now);
        var keptEpisode = new Episode(library.Id, kept.Id, keptOne.Id, 1, null, null, null, Now);
        keptEpisode.AddFile(folder.Id, @"Kalan\S01E01.mkv", 1, Now);
        var goneEpisode = new Episode(library.Id, kept.Id, keptTwo.Id, 1, null, null, null, Now);
        goneEpisode.AddFile(folder.Id, @"Kalan\S02E01.mkv", 1, Now).MarkMissing(Now.AddDays(-31));
        var gone = new Series(library.Id, "Giden", 2016, Now);
        var goneSeason = new Season(library.Id, gone.Id, 1, Now);
        var lastEpisode = new Episode(library.Id, gone.Id, goneSeason.Id, 1, null, null, null, Now);
        lastEpisode.AddFile(folder.Id, @"Giden\S01E01.mkv", 1, Now).MarkMissing(Now.AddDays(-31));
        var trailer = new Video(library.Id, "Giden fragman", Now);
        trailer.MarkAsExtra(gone.Id, ExtraType.Trailer, Now);
        trailer.AddFile(folder.Id, @"Giden\Trailers\f.mkv", 1, Now);
        await using (var seed = database.CreateContext())
        {
            seed.MediaLibraries.Add(library);
            seed.MediaItems.AddRange(kept, keptOne, keptTwo, keptEpisode, goneEpisode, gone, goneSeason, lastEpisode, trailer);
            await seed.SaveChangesAsync(Ct);
        }

        await RunAsync(database);

        await using var context = database.CreateContext();
        var remaining = await context.MediaItems.Select(i => i.Id).ToListAsync(Ct);
        Assert.Equal(new[] { kept.Id, keptOne.Id, keptEpisode.Id }.Order(), remaining.Order());
    }

    private static async Task<MissingCleanupResult> RunAsync(TestDatabase database, DateTime? now = null)
    {
        await using var context = database.CreateContext();
        return await Cleanup(context, now ?? Now).RunAsync(Ct);
    }

    private static MissingFileCleanup Cleanup(Infrastructure.Persistence.MediaDbContext context, DateTime now) =>
        new(context, new PassThroughWriteGate(), new FixedTimeProvider(now), Options.Create(new ScanningOptions()), NullLogger<MissingFileCleanup>.Instance);

    /// <summary>
    /// "Gitti": tek dosyası 31 gündür kayıp, fragmanı ve izleme verisi var. "İki sürüm": bir sürümü 31 gündür kayıp, diğeri mevcut.
    /// "Yakında kayboldu": 5 gündür kayıp.
    /// </summary>
    private static async Task<Seed> SeedAsync(TestDatabase database, Guid userId)
    {
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now.AddDays(-60));
        var folder = library.AddFolder(@"D:\Filmler", Now.AddDays(-60));
        folder.UpdateStatus(SourceStatus.Online, Now);

        var gone = new Movie(library.Id, "Gitti", 2001, Now.AddDays(-60));
        gone.AddFile(folder.Id, "gitti.mkv", 1, Now).MarkMissing(Now.AddDays(-31));
        var trailer = new Video(library.Id, "Gitti fragman", Now.AddDays(-60));
        trailer.MarkAsExtra(gone.Id, ExtraType.Trailer, Now);
        trailer.AddFile(folder.Id, @"Trailers\gitti.mkv", 1, Now).MarkMissing(Now.AddDays(-31));

        var twoVersions = new Movie(library.Id, "İki sürüm", 2002, Now.AddDays(-60));
        twoVersions.AddFile(folder.Id, "iki.mkv", 1, Now);
        twoVersions.AddFile(folder.Id, "iki - 4K.mkv", 1, Now).MarkMissing(Now.AddDays(-31));

        var recent = new Movie(library.Id, "Yakında kayboldu", 2003, Now.AddDays(-60));
        recent.AddFile(folder.Id, "yakın.mkv", 1, Now).MarkMissing(Now.AddDays(-5));

        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        context.MediaItems.AddRange(gone, trailer, twoVersions, recent);
        context.UserItemData.Add(new UserItemData(userId, gone.Id));
        await context.SaveChangesAsync(Ct);
        return new Seed(twoVersions.Id);
    }

    private sealed record Seed(Guid TwoVersions);
}
