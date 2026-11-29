using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Playback;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Infrastructure.Tests.Persistence;

/// <summary>Medya çekirdeği şemasının (P3_1_MediaCore) gerçek SQLite üzerinde doğrulanması.</summary>
public sealed class MediaPersistenceTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Library_movie_file_and_streams_round_trip()
    {
        using var database = await TestDatabase.CreateAsync();
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        var folder = library.AddFolder(@"D:\Filmler", Now);
        var movie = new Movie(library.Id, "Babam ve Oğlum", 2005, Now);
        var file = movie.AddFile(folder.Id, @"Babam ve Oğlum (2005)\Babam ve Oğlum (2005).mkv", 4_000_000_000, Now);
        file.RecordProbe("matroska,webm", TimeSpan.FromMinutes(108), 5_000_000,
        [
            new MediaStream(0, MediaStreamType.Video, "hevc") { Width = 1920, Height = 1080, BitDepth = 10, HdrFormat = HdrFormat.Hdr10 },
            new MediaStream(1, MediaStreamType.Audio, "ac3") { Language = "tur", Channels = 6, IsDefault = true },
            new MediaStream(2, MediaStreamType.Subtitle, "hdmv_pgs_subtitle") { Language = "eng", IsImageSubtitle = true },
        ], Now);

        await using (var context = database.CreateContext())
        {
            context.MediaLibraries.Add(library);
            context.MediaItems.Add(movie);
            await context.SaveChangesAsync(Ct);
        }

        await using (var context = database.CreateContext())
        {
            var loadedLibrary = await context.MediaLibraries.Include(l => l.Folders).SingleAsync(Ct);
            Assert.Equal(@"D:\Filmler", Assert.Single(loadedLibrary.Folders).Path);

            var loaded = await context.MediaItems.Include(i => i.Files).ThenInclude(f => f.Streams).SingleAsync(Ct);
            var loadedMovie = Assert.IsType<Movie>(loaded);
            Assert.Equal("Babam ve Oğlum", loadedMovie.Title);
            var loadedFile = Assert.Single(loadedMovie.Files);
            Assert.Equal(TimeSpan.FromMinutes(108).Ticks, loadedFile.DurationTicks);
            Assert.Equal(3, loadedFile.Streams.Count);
            Assert.Contains(loadedFile.Streams, s => s is { Type: MediaStreamType.Video, HdrFormat: HdrFormat.Hdr10, BitDepth: 10 });
            Assert.Contains(loadedFile.Streams, s => s is { Type: MediaStreamType.Subtitle, IsImageSubtitle: true });
        }
    }

    [Fact]
    public async Task Movies_and_videos_share_one_table_and_load_as_their_types()
    {
        using var database = await TestDatabase.CreateAsync();
        var library = MediaLibrary.Create("Karışık", LibraryKind.Videos, Now);

        await using (var context = database.CreateContext())
        {
            context.MediaLibraries.Add(library);
            context.MediaItems.AddRange(new Movie(library.Id, "Film", 2020, Now), new Video(library.Id, "Tatil", Now));
            await context.SaveChangesAsync(Ct);
        }

        await using (var context = database.CreateContext())
        {
            var items = await context.MediaItems.OrderBy(i => i.Kind).ToListAsync(Ct);
            Assert.IsType<Movie>(items[0]);
            Assert.IsType<Video>(items[1]);
            Assert.Equal(1, await context.MediaItems.OfType<Video>().CountAsync(Ct));
        }
    }

    [Fact]
    public async Task Sort_title_orders_with_turkish_collation_in_linq_queries()
    {
        using var database = await TestDatabase.CreateAsync();
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        string[] expected = ["Çiçek Abbas", "Dağ", "Işıklar", "İnek Şaban", "Ölümlü Dünya", "Şaban Oğlu Şaban", "Üç Harfliler"];

        await using (var context = database.CreateContext())
        {
            context.MediaLibraries.Add(library);
            context.MediaItems.AddRange(expected.Reverse().Select(title => new Movie(library.Id, title, null, Now)));
            await context.SaveChangesAsync(Ct);
        }

        await using (var context = database.CreateContext())
        {
            var titles = await context.MediaItems.OrderBy(i => i.SortTitle).Select(i => i.Title).ToListAsync(Ct);
            Assert.Equal(expected, titles);
        }
    }

    [Fact]
    public async Task Folder_path_uniqueness_is_case_insensitive_in_database_too()
    {
        using var database = await TestDatabase.CreateAsync();
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        library.AddFolder(@"D:\Filmler", Now);

        await using (var context = database.CreateContext())
        {
            context.MediaLibraries.Add(library);
            await context.SaveChangesAsync(Ct);
        }

        // Alan kuralını atlayan doğrudan SQL bile veritabanı kısıtına takılır (savunma derinliği).
        await using (var context = database.CreateContext())
        {
            var exception = await Assert.ThrowsAnyAsync<Exception>(() => context.Database.ExecuteSqlAsync(
                $"INSERT INTO LibraryFolder (Id, LibraryId, Path, IsNetworkPath, Status) VALUES ({Guid.CreateVersion7()}, {library.Id}, {@"d:\FILMLER"}, 0, 0)", Ct));
            Assert.Contains("UNIQUE", exception.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Deleting_library_cascades_to_items_files_streams_artwork_and_user_data_only()
    {
        using var database = await TestDatabase.CreateAsync();
        var userId = await database.CreateUserAsync();
        var deleted = MediaLibrary.Create("Silinecek", LibraryKind.Movies, Now);
        var kept = MediaLibrary.Create("Kalacak", LibraryKind.Movies, Now);
        var deletedFolder = deleted.AddFolder(@"D:\Silinecek", Now);
        var keptFolder = kept.AddFolder(@"D:\Kalacak", Now);
        var deletedMovie = new Movie(deleted.Id, "A", null, Now);
        deletedMovie.AddFile(deletedFolder.Id, "a.mkv", 1, Now).RecordProbe(null, null, null, [new MediaStream(0, MediaStreamType.Video, "h264")], Now);
        var keptMovie = new Movie(kept.Id, "B", null, Now);
        keptMovie.AddFile(keptFolder.Id, "b.mkv", 1, Now);

        await using (var context = database.CreateContext())
        {
            context.MediaLibraries.AddRange(deleted, kept);
            context.MediaItems.AddRange(deletedMovie, keptMovie);
            context.Artworks.Add(Artwork.Create(deletedMovie.Id, ArtworkType.Poster, ArtworkSource.User, "a.webp", 1, 1, Now));
            context.UserItemData.AddRange(new UserItemData(userId, deletedMovie.Id), new UserItemData(userId, keptMovie.Id));
            await context.SaveChangesAsync(Ct);
        }

        await using (var context = database.CreateContext())
        {
            context.MediaLibraries.Remove(await context.MediaLibraries.SingleAsync(l => l.Id == deleted.Id, Ct));
            await context.SaveChangesAsync(Ct);
        }

        await using (var context = database.CreateContext())
        {
            Assert.Equal(1, await context.LibraryFolders.CountAsync(Ct));
            Assert.Equal(keptMovie.Id, (await context.MediaItems.SingleAsync(Ct)).Id);
            Assert.Equal(1, await context.MediaFiles.CountAsync(Ct));
            Assert.Equal(0, await context.Set<MediaStream>().CountAsync(Ct));
            Assert.Equal(0, await context.Artworks.CountAsync(Ct));
            Assert.Equal(keptMovie.Id, (await context.UserItemData.SingleAsync(Ct)).MediaItemId);
        }
    }

    [Fact]
    public async Task Second_artwork_of_same_type_for_an_item_is_rejected()
    {
        using var database = await TestDatabase.CreateAsync();
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        var movie = new Movie(library.Id, "A", null, Now);

        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        context.MediaItems.Add(movie);
        context.Artworks.AddRange(
            Artwork.Create(movie.Id, ArtworkType.Poster, ArtworkSource.User, "1.webp", 1, 1, Now),
            Artwork.Create(movie.Id, ArtworkType.Poster, ArtworkSource.User, "2.webp", 1, 1, Now));

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(Ct));
    }
}
