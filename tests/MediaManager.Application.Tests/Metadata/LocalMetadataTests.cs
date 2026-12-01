using MediaManager.Application.Metadata;
using MediaManager.Application.Scanning;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Application.Tests.Metadata;

/// <summary>Yerel metadata birleştirme (İB 6.5a, P0 §6, ADR-0033): NFO → gömülü → dosya adı; kilitli alanlar korunur.</summary>
public sealed class LocalMetadataTests
{
    private const string Movies = @"D:\Filmler";
    private const string Shows = @"D:\Diziler";
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Movie_nfo_fills_metadata_and_shared_names_are_reused()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await LibraryAsync(database, LibraryKind.Movies, Movies);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(Movies, @"Film (2010)\Film (2010).mkv")
            .AddFile(Movies, @"Film (2010)\movie.nfo", content: Nfo("Uzun Film Adı", genres: ["Dram", "Komedi"], plot: "Konu.", country: "Turkey", set: "Seri"))
            .AddFile(Movies, @"Diğer (2011)\Diğer (2011).mkv")
            .AddFile(Movies, @"Diğer (2011)\Diğer (2011).nfo", content: Nfo("Diğer", genres: ["DRAM"]));

        await ScanAsync(database, fileSystem, libraryId);

        await using var context = database.CreateContext();
        var movie = await context.MediaItems.Include(i => i.Genres).Include(i => i.People).SingleAsync(i => i.Year == 2010, Ct);
        Assert.Equal(("Uzun Film Adı", "Konu.", "Original"), (movie.Title, movie.Overview, movie.OriginalTitle));
        Assert.Equal(["dram", "komedi"], movie.Genres.Select(g => g.NormalizedName).Order(StringComparer.Ordinal)); // ilk görülen yazım korunur
        Assert.Equal(["TR"], movie.Countries.Select(c => c.Code));
        Assert.Equal([PersonRole.Actor, PersonRole.Director], movie.People.OrderBy(p => p.SortOrder).Select(p => p.Role));
        Assert.Equal(2, await context.Genres.CountAsync(Ct)); // "DRAM" aynı tür
        var collection = await context.Collections.SingleAsync(Ct);
        Assert.Equal((collection.Id, movie.Id), await context.CollectionItems.Select(c => new ValueTuple<Guid, Guid>(c.CollectionId, c.MediaItemId)).SingleAsync(Ct));
        Assert.NotNull(movie.NfoModifiedAt);
    }

    [Fact]
    public async Task Clean_embedded_title_beats_the_file_name_but_release_names_do_not()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await LibraryAsync(database, LibraryKind.Movies, Movies);
        var fileSystem = new FakeMediaFileSystem().AddFile(Movies, "Temiz (2001).mkv").AddFile(Movies, "Kirli (2002).mkv");
        await ScanAsync(database, fileSystem, libraryId);

        await ProbeAsync(database, fileSystem, new Dictionary<string, EmbeddedMetadata>
        {
            [@"D:\Filmler\Temiz (2001).mkv"] = new("Temiz Başlık", 1999, "Gerilim; Suç", "Gömülü açıklama."),
            [@"D:\Filmler\Kirli (2002).mkv"] = new("Kirli.2002.1080p.BluRay.x264-GRP", null, null, null),
        });

        await using var context = database.CreateContext();
        var clean = await context.MediaItems.Include(i => i.Genres).SingleAsync(i => i.Overview != null, Ct);
        Assert.Equal(("Temiz Başlık", 1999, "Gömülü açıklama."), (clean.Title, clean.Year, clean.Overview));
        Assert.Equal(["Gerilim", "Suç"], clean.Genres.Select(g => g.Name).Order(StringComparer.Ordinal));
        Assert.Equal(("Kirli", 2002), await context.MediaItems.Where(i => i.Overview == null).Select(i => new ValueTuple<string, int?>(i.Title, i.Year)).SingleAsync(Ct));
    }

    [Fact]
    public async Task Locked_fields_survive_and_nfo_changes_or_removal_are_picked_up_on_rescan()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await LibraryAsync(database, LibraryKind.Movies, Movies);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(Movies, @"Film (2010)\Film (2010).mkv")
            .AddFile(Movies, @"Film (2010)\Film (2010).nfo", content: Nfo("NFO Başlığı", plot: "İlk konu."));
        await ScanAsync(database, fileSystem, libraryId);
        await using (var context = database.CreateContext())
        {
            var movie = await context.MediaItems.SingleAsync(Ct);
            movie.SetOverview("Kullanıcının açıklaması.", Now);
            movie.SetLockedFields(MetadataField.Overview, Now);
            await context.SaveChangesAsync(Ct);
        }

        fileSystem.AddFile(Movies, @"Film (2010)\Film (2010).nfo", modified: Now, content: Nfo("Yeni NFO Başlığı", plot: "Yeni konu."));
        await ScanAsync(database, fileSystem, libraryId);
        await using (var context = database.CreateContext())
        {
            var movie = await context.MediaItems.SingleAsync(Ct);
            Assert.Equal(("Yeni NFO Başlığı", "Kullanıcının açıklaması."), (movie.Title, movie.Overview));
        }

        fileSystem.RemoveFile(Movies, @"Film (2010)\Film (2010).nfo");
        await ScanAsync(database, fileSystem, libraryId);
        await using (var context = database.CreateContext())
        {
            var movie = await context.MediaItems.SingleAsync(Ct);
            Assert.Equal(("Film", null), (movie.Title, movie.NfoModifiedAt));
        }
    }

    /// <summary>NFO filmi yeniden adlandırsa da sonradan eklenen sürüm aynı filme bağlanır.</summary>
    [Fact]
    public async Task New_version_joins_a_movie_renamed_by_its_nfo()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await LibraryAsync(database, LibraryKind.Movies, Movies);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(Movies, @"Film (2010)\Film (2010).mkv")
            .AddFile(Movies, @"Film (2010)\movie.nfo", content: Nfo("Bambaşka Ad"));
        await ScanAsync(database, fileSystem, libraryId);

        fileSystem.AddFile(Movies, @"Film (2010)\Film (2010) - 4K.mkv");
        await ScanAsync(database, fileSystem, libraryId);

        await using var context = database.CreateContext();
        var movie = await context.MediaItems.Include(i => i.Files).SingleAsync(Ct);
        Assert.Equal(("Bambaşka Ad", 2), (movie.Title, movie.Files.Count));
    }

    [Fact]
    public async Task Series_season_and_episode_nfos_are_read_and_renamed_series_keeps_new_episodes()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await LibraryAsync(database, LibraryKind.TvShows, Shows);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(Shows, @"Dizi\Season 01\Dizi S01E01.mkv")
            .AddFile(Shows, @"Dizi\tvshow.nfo", content: "<tvshow><title>Dizinin Asıl Adı</title><plot>Dizi konusu.</plot><genre>Dram</genre></tvshow>")
            .AddFile(Shows, @"Dizi\Season 01\season.nfo", content: "<season><title>Başlangıç</title></season>")
            .AddFile(Shows, @"Dizi\Season 01\Dizi S01E01.nfo", content: "<episodedetails><title>İlk Bölüm</title><plot>Bölüm konusu.</plot></episodedetails>");
        await ScanAsync(database, fileSystem, libraryId);

        fileSystem.AddFile(Shows, @"Dizi\Season 01\Dizi S01E02.mkv");
        await ScanAsync(database, fileSystem, libraryId);

        await using var context = database.CreateContext();
        var series = await context.MediaItems.Include(i => i.Genres).SingleAsync(i => i.Kind == MediaItemKind.Series, Ct);
        Assert.Equal(("Dizinin Asıl Adı", "Dizi konusu.", "Dram"), (series.Title, series.Overview, series.Genres.Single().Name));
        Assert.Equal("Başlangıç", (await context.MediaItems.SingleAsync(i => i.Kind == MediaItemKind.Season, Ct)).Title);
        var episodes = await context.MediaItems.Where(i => i.Kind == MediaItemKind.Episode).OrderBy(i => i.IndexNumber).ToListAsync(Ct);
        Assert.Equal([("İlk Bölüm", "Bölüm konusu."), (string.Empty, null)], episodes.Select(e => (e.Title, e.Overview)));
        Assert.All(episodes, episode => Assert.Equal(series.Id, episode.SeriesId));
    }

    [Fact]
    public async Task Items_from_before_local_metadata_are_merged_on_the_next_scan()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await LibraryAsync(database, LibraryKind.Movies, Movies);
        var fileSystem = new FakeMediaFileSystem().AddFile(Movies, @"Film (2010)\Film (2010).mkv");
        await using (var context = database.CreateContext())
        {
            var folder = await context.LibraryFolders.SingleAsync(Ct);
            var old = new Movie(libraryId, "Eski Kayıt", 2010, Now);
            old.AddFile(folder.Id, @"Film (2010)\Film (2010).mkv", 1000, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            context.MediaItems.Add(old);
            await context.SaveChangesAsync(Ct);
        }

        fileSystem.AddFile(Movies, @"Film (2010)\movie.nfo", content: Nfo("NFO Adı"));
        await ScanAsync(database, fileSystem, libraryId);

        await using var check = database.CreateContext();
        var movie = await check.MediaItems.SingleAsync(Ct);
        Assert.Equal("NFO Adı", movie.Title);
        Assert.NotNull(movie.MetadataRefreshedAt);
    }

    [Fact]
    public async Task Orphan_names_are_removed_by_maintenance()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await LibraryAsync(database, LibraryKind.Movies, Movies);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(Movies, "Film (2010).mkv")
            .AddFile(Movies, "Film (2010).nfo", content: Nfo("Film", genres: ["Dram"], set: "Seri"));
        await ScanAsync(database, fileSystem, libraryId);

        fileSystem.AddFile(Movies, "Film (2010).nfo", modified: Now, content: "<movie><title>Film</title></movie>");
        await ScanAsync(database, fileSystem, libraryId);
        await using var context = database.CreateContext();
        var removed = await new OrphanMetadataCleanup(context, new PassThroughWriteGate()).RunAsync(Ct);

        Assert.Equal(4, removed); // tür, iki kişi, koleksiyon
        Assert.Equal(0, await context.Genres.CountAsync(Ct) + await context.People.CountAsync(Ct) + await context.Collections.CountAsync(Ct));
    }

    private static string Nfo(string title, string[]? genres = null, string? plot = null, string? country = null, string? set = null) =>
        $"""
        <movie>
          <title>{title}</title>
          <originaltitle>Original</originaltitle>
          {(plot is null ? string.Empty : $"<plot>{plot}</plot>")}
          {string.Concat((genres ?? []).Select(g => $"<genre>{g}</genre>"))}
          {(country is null ? string.Empty : $"<country>{country}</country>")}
          {(set is null ? string.Empty : $"<set><name>{set}</name></set>")}
          <actor><name>Oyuncu Bir</name><role>Rol</role></actor>
          <director>Yönetmen Bir</director>
        </movie>
        """;

    private static async Task<Guid> LibraryAsync(TestDatabase database, LibraryKind kind, string folder)
    {
        var library = MediaLibrary.Create($"Kütüphane {Guid.NewGuid():N}", kind, Now);
        library.AddFolder(folder, Now);
        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        await context.SaveChangesAsync(Ct);
        return library.Id;
    }

    private static async Task ScanAsync(TestDatabase database, FakeMediaFileSystem fileSystem, Guid libraryId)
    {
        await using var context = database.CreateContext();
        var scanner = new LibraryScanner(context, fileSystem, new PassThroughWriteGate(), new FixedTimeProvider(Now),
            TestServices.Metadata(context, fileSystem, Now), NullLogger<LibraryScanner>.Instance);
        await scanner.ScanAsync(libraryId, null, new RecordingProgress(), Ct);
    }

    private static async Task ProbeAsync(TestDatabase database, FakeMediaFileSystem fileSystem, Dictionary<string, EmbeddedMetadata> tags)
    {
        var probe = new FakeMediaProbe();
        foreach (var (path, metadata) in tags)
        {
            probe.Returns(path, new Abstractions.ProbeResult(null, "matroska,webm", TimeSpan.FromMinutes(90), null,
                [new MediaStream(0, MediaStreamType.Video, "h264")], metadata));
        }

        await using var context = database.CreateContext();
        foreach (var folder in await context.LibraryFolders.ToListAsync(Ct))
        {
            folder.UpdateStatus(SourceStatus.Online, Now);
        }

        await context.SaveChangesAsync(Ct);
        var service = new MediaProbeService(context, probe, new PassThroughWriteGate(), new FixedTimeProvider(Now),
            TestServices.Metadata(context, fileSystem, Now), NullLogger<MediaProbeService>.Instance);
        await service.ProbePendingAsync((await context.MediaLibraries.SingleAsync(Ct)).Id, new RecordingProgress(), Ct);
    }
}
