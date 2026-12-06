using MediaManager.Application.Scanning;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Application.Tests.Scanning;

public sealed class LibraryScannerTests
{
    private const string MoviesFolder = @"D:\Filmler";
    private const string SecondFolder = @"E:\Arşiv";
    private static readonly DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task New_videos_become_movies_or_videos_and_other_files_are_ignored()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(MoviesFolder, @"Babam ve Oğlum (2005)\Babam ve Oğlum (2005).mkv")
            .AddFile(MoviesFolder, @"Babam ve Oğlum (2005)\Babam ve Oğlum (2005).tr.srt")
            .AddFile(MoviesFolder, @"Babam ve Oğlum (2005)\poster.jpg")
            .AddFile(MoviesFolder, "Düğün (2019).mp4");

        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal(Summary(seen: 2, added: 2), summary);
        await using var context = database.CreateContext();
        var movies = await context.MediaItems.OfType<Movie>().Include(m => m.Files).OrderBy(m => m.Year).ToListAsync(Ct);
        Assert.Equal(new (string, int?)[] { ("Babam ve Oğlum", 2005), ("Düğün", 2019) }, movies.Select(m => (m.Title, m.Year)));
        Assert.All(movies, movie => Assert.False(movie.IsUnmatched));
        Assert.Equal(@"Babam ve Oğlum (2005)\Babam ve Oğlum (2005).mkv", Assert.Single(movies[0].Files).RelativePath);
    }

    [Fact]
    public async Task Unrecognized_files_in_movies_library_become_unmatched_videos()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem().AddFile(MoviesFolder, "tatil videosu.mp4");

        await ScanAsync(database, fileSystem, libraryId);

        await using var context = database.CreateContext();
        var video = Assert.IsType<Video>(await context.MediaItems.SingleAsync(Ct));
        Assert.Equal("tatil videosu", video.Title);
        Assert.True(video.IsUnmatched);
    }

    [Fact]
    public async Task Videos_library_never_creates_movies_or_unmatched_items()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Videos, @"E:\Videolar");
        var fileSystem = new FakeMediaFileSystem().AddFile(@"E:\Videolar", "Düğün (2019).mp4");

        await ScanAsync(database, fileSystem, libraryId);

        await using var context = database.CreateContext();
        var video = Assert.IsType<Video>(await context.MediaItems.SingleAsync(Ct));
        Assert.False(video.IsUnmatched);
    }

    [Fact]
    public async Task Samples_and_system_folders_are_ignored()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(MoviesFolder, @"Film (2010)\Film (2010).mkv")
            .AddFile(MoviesFolder, @"Film (2010)\Film (2010)-sample.mkv")
            .AddFile(MoviesFolder, @"@eaDir\Film (2010).mkv\SYNOFILE.mkv")
            .AddFile(MoviesFolder, @"$RECYCLE.BIN\Eski (1999).mkv");

        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal(Summary(seen: 1, added: 1), summary);
    }

    [Fact]
    public async Task Versions_and_parts_of_the_same_movie_share_one_item()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(MoviesFolder, @"Film (2010)\Film (2010) - 4K.mkv")
            .AddFile(MoviesFolder, @"Film (2010)\Film (2010) - 1080p.mkv")
            .AddFile(MoviesFolder, @"Uzun (1990)\Uzun (1990) cd1.avi")
            .AddFile(MoviesFolder, @"Uzun (1990)\Uzun (1990) cd2.avi");
        await ScanAsync(database, fileSystem, libraryId);

        // Sonradan eklenen sürüm mevcut filme katılır.
        fileSystem.AddFile(MoviesFolder, @"Film (2010)\Film (2010) - Director's Cut.mkv");
        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal(Summary(seen: 5, added: 1), summary);
        await using var context = database.CreateContext();
        var movies = await context.MediaItems.OfType<Movie>().Include(m => m.Files).OrderBy(m => m.Year).ToListAsync(Ct);
        Assert.Equal(2, movies.Count);
        Assert.Equal(new (string?, int?)[] { (null, 1), (null, 2) }, movies[0].Files.OrderBy(f => f.PartNumber).Select(f => (f.VersionLabel, f.PartNumber)));
        Assert.Equal(new[] { "1080p", "4K", "Director's Cut" }, movies[1].Files.Select(f => f.VersionLabel!).Order(StringComparer.Ordinal));
        Assert.Empty(await context.ScanIssues.ToListAsync(Ct));
    }

    [Fact]
    public async Task Same_movie_without_a_version_label_is_kept_and_reported_as_duplicate()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder, SecondFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(MoviesFolder, @"Film (2010)\Film (2010).mkv")
            .AddFile(SecondFolder, @"Film (2010).mkv");

        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal((2, 1), (summary.Added, summary.Issues));
        await using var context = database.CreateContext();
        var movie = await context.MediaItems.Include(m => m.Files).SingleAsync(Ct);
        Assert.Equal(2, movie.Files.Count);
        var issue = await context.ScanIssues.SingleAsync(Ct);
        Assert.Equal((ScanIssueSeverity.Info, ScanIssueCode.Duplicate), (issue.Severity, issue.Code));
    }

    [Fact]
    public async Task Extras_are_attached_to_their_movie_and_hidden_owner_falls_back_to_unmatched()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(MoviesFolder, @"Film (2010)\Film (2010) - 4K.mkv")
            .AddFile(MoviesFolder, @"Film (2010)\Trailers\Fragman.mkv")
            .AddFile(MoviesFolder, @"Film (2010)\Film (2010)-behindthescenes.mkv")
            .AddFile(MoviesFolder, @"Sahipsiz\Trailers\Fragman.mkv");

        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal((4, 4, 1), (summary.FilesSeen, summary.Added, summary.Issues));
        await using var context = database.CreateContext();
        var movie = await context.MediaItems.OfType<Movie>().SingleAsync(Ct);
        var extras = await context.MediaItems.Where(i => i.ParentId == movie.Id).OrderBy(i => i.ExtraType).ToListAsync(Ct);
        Assert.Equal(new[] { ExtraType.Trailer, ExtraType.BehindTheScenes }, extras.Select(e => e.ExtraType!.Value));
        Assert.All(extras, extra => Assert.IsType<Video>(extra));
        var orphan = await context.MediaItems.SingleAsync(i => i.IsUnmatched, Ct);
        Assert.Null(orphan.ParentId);
        var issue = await context.ScanIssues.SingleAsync(Ct);
        Assert.Equal((ScanIssueCode.ExtraWithoutOwner, @"Sahipsiz\Trailers\Fragman.mkv"), (issue.Code, issue.RelativePath));
    }

    [Fact]
    public async Task Extra_in_a_folder_with_several_movies_goes_to_the_movie_its_name_starts_with()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(MoviesFolder, "Alien (1979).mkv")
            .AddFile(MoviesFolder, "Aliens (1986).mkv")
            .AddFile(MoviesFolder, "Aliens (1986)-trailer.mkv");

        await ScanAsync(database, fileSystem, libraryId);

        await using var context = database.CreateContext();
        var aliens = await context.MediaItems.SingleAsync(i => i.Year == 1986, Ct);
        Assert.Equal(aliens.Id, (await context.MediaItems.SingleAsync(i => i.ExtraType != null, Ct)).ParentId);
    }

    [Fact]
    public async Task Rescanning_unchanged_folder_adds_nothing_and_changed_file_needs_new_probe()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem().AddFile(MoviesFolder, "A (2001).mkv", size: 100).AddFile(MoviesFolder, "B (2002).mkv", size: 100);
        await ScanAsync(database, fileSystem, libraryId);
        await MarkAllProbedAsync(database);
        var fingerprints = fileSystem.FingerprintsComputed;

        var unchanged = await ScanAsync(database, fileSystem, libraryId);
        Assert.Equal(fingerprints, fileSystem.FingerprintsComputed);

        fileSystem.AddFile(MoviesFolder, "a (2001).MKV", size: 999);
        var changed = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal((0, 0), (unchanged.Added, unchanged.Changed));
        Assert.Equal((0, 1), (changed.Added, changed.Changed));
        Assert.Equal(fingerprints + 1, fileSystem.FingerprintsComputed);
        await using var context = database.CreateContext();
        Assert.Equal(2, await context.MediaItems.CountAsync(Ct));
        Assert.Equal(1, await context.MediaFiles.CountAsync(f => f.ProbedAt == null, Ct));
    }

    [Fact]
    public async Task Vanished_file_is_kept_as_missing_and_restored_when_it_returns()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem().AddFile(MoviesFolder, "A (2001).mkv").AddFile(MoviesFolder, "B (2002).mkv");
        await ScanAsync(database, fileSystem, libraryId);

        fileSystem.RemoveFile(MoviesFolder, "A (2001).mkv");
        var gone = await ScanAsync(database, fileSystem, libraryId);
        var again = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal((1, 0), (gone.Missing, again.Missing));
        await using (var context = database.CreateContext())
        {
            var file = await context.MediaFiles.SingleAsync(f => f.RelativePath == "A (2001).mkv", Ct);
            Assert.Equal((MediaFileState.Missing, Now), (file.State, file.MissingSince));
            Assert.Equal(2, await context.MediaItems.CountAsync(Ct));
        }

        fileSystem.AddFile(MoviesFolder, "A (2001).mkv");
        var back = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal((1, 0), (back.Restored, back.Added));
        await using (var context = database.CreateContext())
        {
            var file = await context.MediaFiles.SingleAsync(f => f.RelativePath == "A (2001).mkv", Ct);
            Assert.Equal((MediaFileState.Present, null), (file.State, file.MissingSince));
        }
    }

    [Fact]
    public async Task Renamed_or_moved_file_keeps_its_item_and_record()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder, SecondFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(MoviesFolder, @"Film (2010)\Film (2010).mkv", size: 5000, content: "film")
            .AddFile(MoviesFolder, @"Diğer (2011).mkv", size: 5000, content: "diğer")
            .AddEmptyFolder(SecondFolder);
        await ScanAsync(database, fileSystem, libraryId);
        var (itemId, fileId) = await SingleFileAsync(database, "Film");

        // Yeniden adlandırma aynı klasörde, taşıma başka klasöre.
        fileSystem.RemoveFile(MoviesFolder, @"Film (2010)\Film (2010).mkv").AddFile(MoviesFolder, @"Filmler\Film Adı (2010).mkv", size: 5000, content: "film");
        fileSystem.RemoveFile(MoviesFolder, "Diğer (2011).mkv").AddFile(SecondFolder, "Diğer (2011).mkv", size: 5000, content: "diğer");
        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal((0, 2, 0), (summary.Added, summary.Moved, summary.Missing));
        await using var context = database.CreateContext();
        Assert.Equal(2, await context.MediaItems.CountAsync(Ct));
        var file = await context.MediaFiles.SingleAsync(f => f.Id == fileId, Ct);
        Assert.Equal((itemId, @"Filmler\Film Adı (2010).mkv", MediaFileState.Present), (file.MediaItemId, file.RelativePath, file.State));
        var folders = await context.LibraryFolders.ToDictionaryAsync(f => f.Path, f => f.Id, Ct);
        Assert.Equal(folders[SecondFolder], (await context.MediaFiles.SingleAsync(f => f.RelativePath == "Diğer (2011).mkv", Ct)).LibraryFolderId);
    }

    [Fact]
    public async Task File_missing_since_an_earlier_scan_is_found_when_it_reappears_elsewhere()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem().AddFile(MoviesFolder, "A (2001).mkv", content: "a");
        await ScanAsync(database, fileSystem, libraryId);
        var (_, fileId) = await SingleFileAsync(database, "A");

        fileSystem.RemoveFile(MoviesFolder, "A (2001).mkv");
        await ScanAsync(database, fileSystem, libraryId);
        fileSystem.AddFile(MoviesFolder, @"Yeni\A (2001).mkv", content: "a");
        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal((0, 1), (summary.Added, summary.Moved));
        await using var context = database.CreateContext();
        var file = await context.MediaFiles.SingleAsync(Ct);
        Assert.Equal((fileId, @"Yeni\A (2001).mkv", MediaFileState.Present, null), (file.Id, file.RelativePath, file.State, file.MissingSince));
    }

    [Fact]
    public async Task Unreadable_new_file_is_added_and_reported()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem().AddFile(MoviesFolder, "A (2001).mkv").Unreadable(MoviesFolder, "A (2001).mkv");

        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal((1, 1), (summary.Added, summary.Issues));
        await using var context = database.CreateContext();
        Assert.Null((await context.MediaFiles.SingleAsync(Ct)).Fingerprint);
        Assert.Equal(ScanIssueCode.Unreadable, (await context.ScanIssues.SingleAsync(Ct)).Code);
    }

    [Fact]
    public async Task External_subtitles_are_matched_to_videos_and_removed_when_deleted()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(MoviesFolder, @"Film (2010)\Film (2010).mkv")
            .AddFile(MoviesFolder, @"Film (2010)\Film (2010).tr.srt")
            .AddFile(MoviesFolder, @"Film (2010)\Film (2010).en.forced.srt")
            .AddFile(MoviesFolder, @"Film (2010)\Subs\Film (2010).eng.sdh.srt")
            .AddFile(MoviesFolder, @"Film (2010)\Subs\Turkish.srt")
            .AddFile(MoviesFolder, @"Seri.tr (2012).mkv")
            .AddFile(MoviesFolder, @"Seri.tr (2012).srt")
            .AddFile(MoviesFolder, @"Seri.tr (2012).tr.srt")
            .AddFile(MoviesFolder, @"Klip.tr.mkv")
            .AddFile(MoviesFolder, @"Klip.tr.srt")
            .AddFile(MoviesFolder, @"Başka (2013).mkv")
            .AddFile(MoviesFolder, @"Kimsesiz.srt");

        var summary = await ScanAsync(database, fileSystem, libraryId);

        await using (var context = database.CreateContext())
        {
            var film = await context.MediaFiles.SingleAsync(f => f.RelativePath == @"Film (2010)\Film (2010).mkv", Ct);
            var subtitles = await context.ExternalSubtitles.Where(s => s.MediaFileId == film.Id).OrderBy(s => s.RelativePath).ToListAsync(Ct);
            Assert.Equal(
                new (string, string?, bool, bool)[]
                {
                    (@"Film (2010)\Film (2010).en.forced.srt", "eng", true, false),
                    (@"Film (2010)\Film (2010).tr.srt", "tur", false, false),
                    (@"Film (2010)\Subs\Film (2010).eng.sdh.srt", "eng", false, true),
                    (@"Film (2010)\Subs\Turkish.srt", null, false, false),
                },
                subtitles.Select(s => (s.RelativePath, s.Language, s.IsForced, s.IsHearingImpaired)));

            var series = await context.MediaFiles.SingleAsync(f => f.RelativePath == "Seri.tr (2012).mkv", Ct);
            Assert.Equal(2, await context.ExternalSubtitles.CountAsync(s => s.MediaFileId == series.Id, Ct));
            var clip = await context.MediaFiles.SingleAsync(f => f.RelativePath == "Klip.tr.mkv", Ct);
            Assert.Null((await context.ExternalSubtitles.SingleAsync(s => s.MediaFileId == clip.Id, Ct)).Language);
            Assert.Equal(7, await context.ExternalSubtitles.CountAsync(Ct));
            var orphan = await context.ScanIssues.SingleAsync(Ct);
            Assert.Equal((ScanIssueCode.OrphanSubtitle, "Kimsesiz.srt"), (orphan.Code, orphan.RelativePath));
        }

        Assert.Equal(1, summary.Issues);
        fileSystem.RemoveFile(MoviesFolder, @"Film (2010)\Subs\Turkish.srt");
        await ScanAsync(database, fileSystem, libraryId);

        await using (var context = database.CreateContext())
        {
            Assert.Equal(6, await context.ExternalSubtitles.CountAsync(Ct));
        }
    }

    [Fact]
    public async Task Full_name_match_wins_over_a_word_that_looks_like_a_language()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(MoviesFolder, @"İkili\This.mkv")
            .AddFile(MoviesFolder, @"İkili\This.Is.mkv")
            .AddFile(MoviesFolder, @"İkili\This.Is.srt")
            .AddFile(MoviesFolder, @"İkili\This.en.srt");

        await ScanAsync(database, fileSystem, libraryId);

        await using var context = database.CreateContext();
        var files = await context.MediaFiles.ToDictionaryAsync(f => f.RelativePath, f => f.Id, Ct);
        var subtitles = await context.ExternalSubtitles.ToDictionaryAsync(s => s.RelativePath, Ct);
        Assert.Equal((files[@"İkili\This.Is.mkv"], null), (subtitles[@"İkili\This.Is.srt"].MediaFileId, subtitles[@"İkili\This.Is.srt"].Language));
        Assert.Equal((files[@"İkili\This.mkv"], "eng"), (subtitles[@"İkili\This.en.srt"].MediaFileId, subtitles[@"İkili\This.en.srt"].Language));
    }

    [Fact]
    public async Task Subtitle_with_language_only_name_in_folder_with_single_video_is_matched()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(MoviesFolder, @"Film (2010)\film.mkv")
            .AddFile(MoviesFolder, @"Film (2010)\Türkçe.srt");

        await ScanAsync(database, fileSystem, libraryId);

        await using var context = database.CreateContext();
        Assert.Equal(@"Film (2010)\Türkçe.srt", (await context.ExternalSubtitles.SingleAsync(Ct)).RelativePath);
    }

    [Fact]
    public async Task Offline_folder_is_marked_and_its_files_are_not_missing()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, @"F:\USB");
        var fileSystem = new FakeMediaFileSystem().AddFile(@"F:\USB", "A (2001).mkv").AddFile(@"F:\USB", "A (2001).tr.srt");
        await ScanAsync(database, fileSystem, libraryId);

        fileSystem.Detach(@"F:\USB");
        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal((1, 0), (summary.OfflineFolders, summary.Missing));
        await using var context = database.CreateContext();
        var folder = await context.LibraryFolders.SingleAsync(Ct);
        Assert.Equal(SourceStatus.Offline, folder.Status);
        Assert.Equal(Now, folder.LastOnlineAt);
        Assert.Equal(MediaFileState.Present, (await context.MediaFiles.SingleAsync(Ct)).State);
        Assert.Equal(1, await context.ExternalSubtitles.CountAsync(Ct));
    }

    [Fact]
    public async Task Unreadable_folder_is_reported_and_its_files_are_kept()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem().AddFile(MoviesFolder, "A (2001).mkv");
        await ScanAsync(database, fileSystem, libraryId);

        fileSystem.Deny(MoviesFolder);
        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal((1, 0, 1), (summary.OfflineFolders, summary.Missing, summary.Issues));
        await using var context = database.CreateContext();
        Assert.Equal(SourceStatus.AccessDenied, (await context.LibraryFolders.SingleAsync(Ct)).Status);
        var issue = await context.ScanIssues.SingleAsync(Ct);
        Assert.Equal((ScanIssueSeverity.Error, ScanIssueCode.AccessDenied, null), (issue.Severity, issue.Code, issue.RelativePath));
    }

    [Fact]
    public async Task Each_scan_replaces_the_issues_of_scanned_folders()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder, SecondFolder);
        var fileSystem = new FakeMediaFileSystem().AddFile(MoviesFolder, "Kimsesiz.srt").AddFile(SecondFolder, "Yalnız.srt");
        await ScanAsync(database, fileSystem, libraryId);
        await ScanAsync(database, fileSystem, libraryId);

        // Çevrimdışı klasörün sorunları bir sonraki taramaya kadar korunur.
        fileSystem.RemoveFile(MoviesFolder, "Kimsesiz.srt").Detach(SecondFolder);
        await ScanAsync(database, fileSystem, libraryId);

        await using var context = database.CreateContext();
        Assert.Equal("Yalnız.srt", (await context.ScanIssues.SingleAsync(Ct)).RelativePath);
    }

    [Fact]
    public async Task Files_with_unsafe_relative_paths_are_skipped_and_reported()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Movies, MoviesFolder);
        var fileSystem = new FakeMediaFileSystem().AddFile(MoviesFolder, @"..\dışarı (2001).mkv").AddFile(MoviesFolder, "içeri (2002).mkv");

        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal((1, 1), (summary.Added, summary.Skipped));
        await using var context = database.CreateContext();
        Assert.Equal(ScanIssueCode.InvalidPath, (await context.ScanIssues.SingleAsync(Ct)).Code);
    }

    [Fact]
    public async Task Large_folders_are_saved_in_batches()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Videos, @"E:\Çok");
        var fileSystem = new FakeMediaFileSystem();
        for (var i = 0; i < LibraryScanner.BatchSize + 20; i++)
        {
            fileSystem.AddFile(@"E:\Çok", $"video {i}.mp4");
        }

        var progress = new RecordingProgress();
        var summary = await ScanAsync(database, fileSystem, libraryId, progress);

        Assert.Equal(LibraryScanner.BatchSize + 20, summary.Added);
        Assert.Single(progress.Reports);
    }

    [Fact]
    public async Task Photo_library_adds_photos_and_gallery_videos_with_a_timeline_date()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await CreateLibraryAsync(database, LibraryKind.Photos, @"E:\Foto");
        var modified = new DateTime(2024, 7, 14, 9, 30, 0, DateTimeKind.Utc);
        var fileSystem = new FakeMediaFileSystem()
            .AddFile(@"E:\Foto", @"2024\Tatil\IMG_0001.jpg", modified: modified)
            .AddFile(@"E:\Foto", @"2024\Tatil\IMG_0002.HEIC", modified: modified)
            .AddFile(@"E:\Foto", @"2024\Tatil\VID_0003.mp4", modified: modified)
            .AddFile(@"E:\Foto", @"2024\Tatil\notlar.txt", modified: modified);

        var summary = await ScanAsync(database, fileSystem, libraryId);

        Assert.Equal(3, summary.Added);
        await using var context = database.CreateContext();
        var items = await context.MediaItems.OrderBy(i => i.Title).ToListAsync(Ct);
        Assert.Equal([MediaItemKind.Photo, MediaItemKind.Photo, MediaItemKind.Video], items.Select(i => i.Kind));
        Assert.Equal(["IMG_0001", "IMG_0002", "VID_0003"], items.Select(i => i.Title));
        var local = TimeZoneInfo.ConvertTimeFromUtc(modified, TimeZoneInfo.Local);
        Assert.All(items, item => Assert.Equal(local, item.DateTaken));
        Assert.All(items, item => Assert.Equal(DateTimeKind.Unspecified, item.DateTaken!.Value.Kind));
    }

    private static ScanSummary Summary(int seen, int added) => new(seen, added, 0, 0, 0, 0, 0, 0, 0);

    private static async Task<Guid> CreateLibraryAsync(TestDatabase database, LibraryKind kind, params string[] folders)
    {
        var library = MediaLibrary.Create($"Kütüphane {Guid.NewGuid():N}", kind, Now);
        foreach (var folder in folders)
        {
            library.AddFolder(folder, Now);
        }

        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        await context.SaveChangesAsync(Ct);
        return library.Id;
    }

    private static async Task<ScanSummary> ScanAsync(TestDatabase database, FakeMediaFileSystem fileSystem, Guid libraryId, RecordingProgress? progress = null)
    {
        await using var context = database.CreateContext();
        var scanner = new LibraryScanner(context, fileSystem, new PassThroughWriteGate(), new FixedTimeProvider(Now), TestServices.Metadata(context, fileSystem, Now), NullLogger<LibraryScanner>.Instance);
        return await scanner.ScanAsync(libraryId, null, progress ?? new RecordingProgress(), Ct);
    }

    private static async Task<(Guid ItemId, Guid FileId)> SingleFileAsync(TestDatabase database, string title)
    {
        await using var context = database.CreateContext();
        var item = await context.MediaItems.Include(i => i.Files).SingleAsync(i => i.Title == title, Ct);
        return (item.Id, Assert.Single(item.Files).Id);
    }

    private static async Task MarkAllProbedAsync(TestDatabase database)
    {
        await using var context = database.CreateContext();
        foreach (var file in await context.MediaFiles.ToListAsync(Ct))
        {
            file.RecordProbe(null, null, null, [], Now);
        }

        await context.SaveChangesAsync(Ct);
    }
}
