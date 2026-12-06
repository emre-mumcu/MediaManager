using MediaManager.Application.Audit;
using MediaManager.Application.Libraries;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Operations;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Tests.Libraries;

public sealed class LibraryServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Creating_a_library_saves_folder_status_and_queues_a_scan()
    {
        using var database = await TestDatabase.CreateAsync();
        var fileSystem = new FakeMediaFileSystem().AddEmptyFolder(@"D:\Filmler");
        var queue = new RecordingJobQueue();

        var result = await CreateAsync(database, fileSystem, queue, "Filmler", LibraryKind.Movies, @"D:\Filmler\");

        Assert.True(result.Succeeded, result.Error?.ToString());
        await using var context = database.CreateContext();
        var library = await context.MediaLibraries.Include(l => l.Folders).SingleAsync(Ct);
        Assert.Equal((@"D:\Filmler", SourceStatus.Online), (library.Folders.Single().Path, library.Folders.Single().Status));
        Assert.Equal([(JobKind.LibraryScan, (Guid?)library.Id)], queue.Enqueued);
    }

    [Fact]
    public async Task Unreachable_folder_is_accepted_as_offline()
    {
        using var database = await TestDatabase.CreateAsync();

        var result = await CreateAsync(database, new FakeMediaFileSystem(), new RecordingJobQueue(), "USB", LibraryKind.Videos, @"F:\USB");

        Assert.True(result.Succeeded);
        await using var context = database.CreateContext();
        Assert.Equal(SourceStatus.Offline, (await context.LibraryFolders.SingleAsync(Ct)).Status);
    }

    [Theory]
    [InlineData("Filmler", (LibraryKind)99, @"D:\x", LibraryError.UnsupportedKind)]
    [InlineData("  ", LibraryKind.Movies, @"D:\x", LibraryError.NameInvalid)]
    [InlineData("Göreli", LibraryKind.Movies, @"Filmler", LibraryError.FolderPathNotAbsolute)]
    [InlineData("Boş", LibraryKind.Movies, "", LibraryError.FolderPathNotAbsolute)]
    public async Task Invalid_input_is_reported_without_saving(string name, LibraryKind kind, string folder, LibraryError expected)
    {
        using var database = await TestDatabase.CreateAsync();
        var queue = new RecordingJobQueue();

        var result = await CreateAsync(database, new FakeMediaFileSystem(), queue, name, kind, folder);

        Assert.False(result.Succeeded);
        Assert.Equal(expected, result.Error);
        Assert.Empty(queue.Enqueued);
        await using var context = database.CreateContext();
        Assert.Equal(0, await context.MediaLibraries.CountAsync(Ct));
    }

    [Fact]
    public async Task Library_names_are_unique_ignoring_case_and_turkish_i()
    {
        using var database = await TestDatabase.CreateAsync();
        var fileSystem = new FakeMediaFileSystem();
        await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Filmler", LibraryKind.Movies, @"D:\A");

        var duplicate = await CreateAsync(database, fileSystem, new RecordingJobQueue(), "FİLMLER", LibraryKind.Movies, @"D:\B");

        Assert.False(duplicate.Succeeded);
        Assert.Equal(LibraryError.NameTaken, duplicate.Error);
    }

    [Fact]
    public async Task Adding_a_nested_folder_fails_and_a_sibling_folder_queues_scan()
    {
        using var database = await TestDatabase.CreateAsync();
        var fileSystem = new FakeMediaFileSystem().AddEmptyFolder(@"D:\Filmler").AddEmptyFolder(@"E:\Filmler2");
        var libraryId = (await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Filmler", LibraryKind.Movies, @"D:\Filmler")).Id!.Value;
        var queue = new RecordingJobQueue();

        await using var context = database.CreateContext();
        var service = new LibraryService(context, fileSystem, queue, new FixedTimeProvider(Now), TestAccess.Administrator(context));
        var nested = await service.AddFolderAsync(libraryId, @"D:\Filmler\Yeni", Ct);
        var sibling = await service.AddFolderAsync(libraryId, @"E:\Filmler2", Ct);
        var details = await service.GetAsync(libraryId, Ct);

        Assert.Equal(LibraryError.FoldersNested, nested.Error);
        Assert.True(sibling.Succeeded);
        Assert.Equal(2, details!.Library.Folders.Count);
        Assert.Equal([(JobKind.LibraryScan, (Guid?)libraryId)], queue.Enqueued);
    }

    [Fact]
    public async Task Navigation_links_are_sorted_by_turkish_name()
    {
        using var database = await TestDatabase.CreateAsync();
        var fileSystem = new FakeMediaFileSystem();
        await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Videolar", LibraryKind.Videos, @"D:\V");
        await CreateAsync(database, fileSystem, new RecordingJobQueue(), "İzlenecekler", LibraryKind.Movies, @"D:\I");
        await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Çizgi Filmler", LibraryKind.Movies, @"D:\C");

        await using var context = database.CreateContext();
        var links = await new LibraryService(context, fileSystem, new RecordingJobQueue(), new FixedTimeProvider(Now), TestAccess.Administrator(context)).ListLinksAsync(Ct);

        Assert.Equal(["Çizgi Filmler", "İzlenecekler", "Videolar"], links.Select(l => l.Name));
        Assert.Equal(LibraryKind.Videos, links[^1].Kind);
    }

    [Fact]
    public async Task Duplicate_folder_and_missing_library_have_their_own_codes()
    {
        using var database = await TestDatabase.CreateAsync();
        var fileSystem = new FakeMediaFileSystem().AddEmptyFolder(@"D:\Filmler");
        var libraryId = (await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Filmler", LibraryKind.Movies, @"D:\Filmler")).Id!.Value;

        await using var context = database.CreateContext();
        var service = new LibraryService(context, fileSystem, new RecordingJobQueue(), new FixedTimeProvider(Now), TestAccess.Administrator(context));

        Assert.Equal(LibraryError.FolderAlreadyInLibrary, (await service.AddFolderAsync(libraryId, @"d:\filmler\", Ct)).Error);
        Assert.Equal(LibraryError.LibraryNotFound, (await service.AddFolderAsync(Guid.CreateVersion7(), @"E:\X", Ct)).Error);
        Assert.Equal(LibraryError.FolderPathTooLong, (await service.AddFolderAsync(libraryId, @"E:\" + new string('a', 1100), Ct)).Error);
    }

    [Fact]
    public async Task Mapped_network_drives_are_rejected_with_a_unc_hint()
    {
        using var database = await TestDatabase.CreateAsync();
        var fileSystem = new FakeMediaFileSystem().AddEmptyFolder(@"Z:\Filmler").AddEmptyFolder(@"D:\Filmler").MapNetworkDrive("Z:");

        var created = await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Ağ", LibraryKind.Movies, @"Z:\Filmler");
        var library = await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Yerel", LibraryKind.Movies, @"D:\Filmler");
        await using var context = database.CreateContext();
        var added = await Service(context, fileSystem).AddFolderAsync(library.Id!.Value, @"Z:\Filmler", Ct);

        Assert.Equal(LibraryError.MappedNetworkDrive, created.Error);
        Assert.Equal(LibraryError.MappedNetworkDrive, added.Error);
    }

    [Fact]
    public async Task Unreadable_folder_is_saved_as_access_denied()
    {
        using var database = await TestDatabase.CreateAsync();
        var fileSystem = new FakeMediaFileSystem().AddEmptyFolder(@"D:\Kilitli").Deny(@"D:\Kilitli");

        var result = await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Kilitli", LibraryKind.Movies, @"D:\Kilitli");

        await using var context = database.CreateContext();
        Assert.Equal(SourceStatus.AccessDenied, (await context.LibraryFolders.SingleAsync(f => f.LibraryId == result.Id, Ct)).Status);
    }

    [Fact]
    public async Task Renaming_checks_the_name_and_uniqueness()
    {
        using var database = await TestDatabase.CreateAsync();
        var fileSystem = new FakeMediaFileSystem();
        var movies = (await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Filmler", LibraryKind.Movies, @"D:\F")).Id!.Value;
        await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Belgeseller", LibraryKind.Movies, @"D:\B");
        await using var context = database.CreateContext();
        var service = Service(context, fileSystem);

        Assert.Equal(LibraryError.NameTaken, (await service.RenameAsync(movies, "BELGESELLER", Ct)).Error);
        Assert.Equal(LibraryError.NameInvalid, (await service.RenameAsync(movies, "  ", Ct)).Error);
        Assert.Equal(LibraryError.LibraryNotFound, (await service.RenameAsync(Guid.CreateVersion7(), "X", Ct)).Error);
        Assert.True((await service.RenameAsync(movies, "Sinema", Ct)).Succeeded);
        Assert.True((await service.RenameAsync(movies, "sinema", Ct)).Succeeded); // kendi adının büyük/küçük harf değişimi

        await using var check = database.CreateContext();
        Assert.Equal("sinema", (await check.MediaLibraries.SingleAsync(l => l.Id == movies, Ct)).Name);
    }

    [Fact]
    public async Task Removing_a_folder_deletes_only_items_without_files_elsewhere_and_never_touches_disk()
    {
        using var database = await TestDatabase.CreateAsync();
        var (libraryId, usb, disk) = await SeedTwoFoldersAsync(database);
        var fileSystem = new FakeMediaFileSystem().AddFile(@"F:\USB", "Yalnız USB (2001).mkv");

        await using (var context = database.CreateContext())
        {
            var result = await Service(context, fileSystem).RemoveFolderAsync(libraryId, usb, Ct);
            Assert.True(result.Succeeded);
            Assert.Equal(LibraryError.FolderNotFound, (await Service(context, fileSystem).RemoveFolderAsync(libraryId, usb, Ct)).Error);
        }

        await using var check = database.CreateContext();
        Assert.Equal([disk], await check.LibraryFolders.Select(f => f.Id).ToListAsync(Ct));
        Assert.Equal(["İki Kopya"], await check.MediaItems.Select(i => i.Title).ToListAsync(Ct));
        Assert.Equal(1, await check.MediaFiles.CountAsync(Ct));
        Assert.Equal(1, await check.UserItemData.CountAsync(Ct)); // yalnızca kalan öğenin izleme verisi
        Assert.NotNull(fileSystem.GetFile(@"F:\USB", "Yalnız USB (2001).mkv"));
    }

    [Fact]
    public async Task Deleting_a_library_removes_its_records_and_access_but_not_other_libraries()
    {
        using var database = await TestDatabase.CreateAsync();
        var (libraryId, _, _) = await SeedTwoFoldersAsync(database);
        var fileSystem = new FakeMediaFileSystem();
        var other = (await CreateAsync(database, fileSystem, new RecordingJobQueue(), "Diğer", LibraryKind.Movies, @"E:\Diger")).Id!.Value;
        var viewer = await database.CreateUserAsync();
        await using (var context = database.CreateContext())
        {
            context.UserLibraryAccess.Add(new Domain.Accounts.UserLibraryAccess(viewer, libraryId, Now.UtcDateTime));
            await context.SaveChangesAsync(Ct);
            Assert.True((await Service(context, fileSystem).DeleteAsync(libraryId, Ct)).Succeeded);
        }

        await using var check = database.CreateContext();
        Assert.Equal([other], await check.MediaLibraries.Select(l => l.Id).ToListAsync(Ct));
        Assert.Equal(0, await check.MediaItems.CountAsync(Ct));
        Assert.Equal(0, await check.MediaFiles.CountAsync(Ct));
        Assert.Equal(0, await check.UserItemData.CountAsync(Ct));
        Assert.Equal(0, await check.UserLibraryAccess.CountAsync(Ct));
        Assert.Equal(1, await check.LibraryFolders.CountAsync(Ct));
        Assert.Equal(AuditActions.LibraryDeleted, (await check.AuditLog.SingleAsync(Ct)).Action);
    }

    [Fact]
    public async Task Library_management_is_forbidden_for_regular_users()
    {
        using var database = await TestDatabase.CreateAsync();
        var (libraryId, usb, _) = await SeedTwoFoldersAsync(database);
        await using var context = database.CreateContext();
        var service = new LibraryService(context, new FakeMediaFileSystem(), new RecordingJobQueue(), new FixedTimeProvider(Now),
            TestAccess.For(context, Guid.CreateVersion7(), new MediaManager.Application.Security.AccessProfile([MediaManager.Application.Users.AppRoles.User], null, false)));

        Assert.Equal(LibraryError.Forbidden, (await service.RenameAsync(libraryId, "X", Ct)).Error);
        Assert.Equal(LibraryError.Forbidden, (await service.RemoveFolderAsync(libraryId, usb, Ct)).Error);
        Assert.Equal(LibraryError.Forbidden, (await service.DeleteAsync(libraryId, Ct)).Error);
        Assert.Equal(LibraryError.Forbidden, (await service.ConfigureScanningAsync(libraryId, 0, false, Ct)).Error);
        Assert.Equal(LibraryError.Forbidden, (await service.SetDefaultContentRatingAsync(libraryId, null, Ct)).Error);
        Assert.Equal(1, await context.MediaLibraries.CountAsync(Ct));
    }

    /// <summary>İB 6.4a: klasörle birlikte bütün bölümleri giden dizinin sezonları ve kendisi de silinir.</summary>
    [Fact]
    public async Task Removing_a_folder_removes_series_left_without_episodes()
    {
        using var database = await TestDatabase.CreateAsync();
        var now = Now.UtcDateTime;
        var library = MediaLibrary.Create("Diziler", LibraryKind.TvShows, now);
        var usb = library.AddFolder(@"F:\USB", now);
        var disk = library.AddFolder(@"D:\Arsiv", now);
        var onUsb = new Domain.Media.Series(library.Id, "USB Dizisi", null, now);
        var usbSeason = new Domain.Media.Season(library.Id, onUsb.Id, 1, now);
        var usbEpisode = new Domain.Media.Episode(library.Id, onUsb.Id, usbSeason.Id, 1, null, null, null, now);
        usbEpisode.AddFile(usb.Id, @"USB Dizisi\S01E01.mkv", 1, now);
        var onDisk = new Domain.Media.Series(library.Id, "Disk Dizisi", null, now);
        var diskSeason = new Domain.Media.Season(library.Id, onDisk.Id, 1, now);
        var diskEpisode = new Domain.Media.Episode(library.Id, onDisk.Id, diskSeason.Id, 1, null, null, null, now);
        diskEpisode.AddFile(disk.Id, @"Disk Dizisi\S01E01.mkv", 1, now);
        await using (var seed = database.CreateContext())
        {
            seed.MediaLibraries.Add(library);
            seed.MediaItems.AddRange(onUsb, usbSeason, usbEpisode, onDisk, diskSeason, diskEpisode);
            await seed.SaveChangesAsync(Ct);
        }

        await using var context = database.CreateContext();
        Assert.True((await Service(context, new FakeMediaFileSystem()).RemoveFolderAsync(library.Id, usb.Id, Ct)).Succeeded);

        await using var check = database.CreateContext();
        Assert.Equal(new[] { onDisk.Id, diskSeason.Id, diskEpisode.Id }.Order(), (await check.MediaItems.Select(i => i.Id).ToListAsync(Ct)).Order());
    }

    [Fact]
    public async Task Scan_settings_are_validated_and_saved()
    {
        using var database = await TestDatabase.CreateAsync();
        var (libraryId, _, _) = await SeedTwoFoldersAsync(database);
        await using var context = database.CreateContext();
        var service = Service(context, new FakeMediaFileSystem());

        Assert.Equal(LibraryError.ScanIntervalInvalid, (await service.ConfigureScanningAsync(libraryId, 5, true, Ct)).Error);
        Assert.Equal(LibraryError.LibraryNotFound, (await service.ConfigureScanningAsync(Guid.CreateVersion7(), 60, true, Ct)).Error);
        Assert.True((await service.ConfigureScanningAsync(libraryId, 0, false, Ct)).Succeeded);

        await using var check = database.CreateContext();
        var details = await Service(check, new FakeMediaFileSystem()).GetAsync(libraryId, Ct);
        Assert.Equal((0, false), (details!.Library.ScanIntervalMinutes, details.Library.WatchForChanges));
    }

    [Fact]
    public async Task Scan_issues_are_listed_most_severe_first_for_administrators_only()
    {
        using var database = await TestDatabase.CreateAsync();
        var (libraryId, usb, disk) = await SeedTwoFoldersAsync(database);
        await using (var seed = database.CreateContext())
        {
            var now = Now.UtcDateTime;
            seed.ScanIssues.AddRange(
                new ScanIssue(null, disk, "b.srt", ScanIssueSeverity.Info, ScanIssueCode.OrphanSubtitle, null, now),
                new ScanIssue(null, usb, null, ScanIssueSeverity.Error, ScanIssueCode.AccessDenied, null, now),
                new ScanIssue(null, disk, "a.mkv", ScanIssueSeverity.Warning, ScanIssueCode.Unreadable, "kilitli", now));
            await seed.SaveChangesAsync(Ct);
        }

        await using var context = database.CreateContext();
        var details = await Service(context, new FakeMediaFileSystem()).GetAsync(libraryId, Ct);
        Assert.Equal(3, details!.IssueCount);
        Assert.Equal(
            new[] { (@"F:\USB", ScanIssueCode.AccessDenied), (@"D:\Arsiv", ScanIssueCode.Unreadable), (@"D:\Arsiv", ScanIssueCode.OrphanSubtitle) },
            details.Issues!.Select(i => (i.FolderPath, i.Code)));

        var userId = await database.CreateUserAsync();
        context.UserLibraryAccess.Add(new Domain.Accounts.UserLibraryAccess(userId, libraryId, Now.UtcDateTime));
        await context.SaveChangesAsync(Ct);
        var asUser = await new LibraryService(context, new FakeMediaFileSystem(), new RecordingJobQueue(), new FixedTimeProvider(Now),
                TestAccess.For(context, userId, new MediaManager.Application.Security.AccessProfile([MediaManager.Application.Users.AppRoles.User], null, false)))
            .GetAsync(libraryId, Ct);
        Assert.Equal((0, 0), (asUser!.IssueCount, asUser.Issues!.Count));
    }

    /// <summary>
    /// İki klasörlü kütüphane: "Yalnız USB" yalnızca USB'de, "İki Kopya" hem USB'de hem diskte; ikisinin de izleme verisi var.
    /// </summary>
    private static async Task<(Guid LibraryId, Guid Usb, Guid Disk)> SeedTwoFoldersAsync(TestDatabase database)
    {
        var viewer = await database.CreateUserAsync();
        await using var context = database.CreateContext();
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now.UtcDateTime);
        var usb = library.AddFolder(@"F:\USB", Now.UtcDateTime);
        var disk = library.AddFolder(@"D:\Arsiv", Now.UtcDateTime);
        var onlyUsb = new Domain.Media.Movie(library.Id, "Yalnız USB", 2001, Now.UtcDateTime);
        onlyUsb.AddFile(usb.Id, "Yalnız USB (2001).mkv", 1, Now.UtcDateTime);
        var both = new Domain.Media.Movie(library.Id, "İki Kopya", 2002, Now.UtcDateTime);
        both.AddFile(usb.Id, "İki Kopya (2002).mkv", 1, Now.UtcDateTime);
        both.AddFile(disk.Id, "İki Kopya (2002).mkv", 1, Now.UtcDateTime);
        context.MediaLibraries.Add(library);
        context.MediaItems.AddRange(onlyUsb, both);
        context.UserItemData.AddRange(new Domain.Playback.UserItemData(viewer, onlyUsb.Id), new Domain.Playback.UserItemData(viewer, both.Id));
        await context.SaveChangesAsync(Ct);
        return (library.Id, usb.Id, disk.Id);
    }

    [Fact]
    public async Task Default_age_rating_is_set_and_cleared_and_unknown_ratings_are_rejected()
    {
        using var database = await TestDatabase.CreateAsync();
        var (libraryId, _, _) = await SeedTwoFoldersAsync(database);
        await using var context = database.CreateContext();
        var service = Service(context, new FakeMediaFileSystem());
        var seven = await context.ContentRatings.Where(r => r.Code == "7+").Select(r => r.Id).SingleAsync(Ct);

        Assert.True((await service.SetDefaultContentRatingAsync(libraryId, seven, Ct)).Succeeded);
        Assert.Equal(seven, (await service.GetAsync(libraryId, Ct))!.DefaultContentRatingId);
        Assert.Equal(LibraryError.Invalid, (await service.SetDefaultContentRatingAsync(libraryId, Guid.NewGuid(), Ct)).Error);
        Assert.True((await service.SetDefaultContentRatingAsync(libraryId, null, Ct)).Succeeded);
        Assert.Null((await service.GetAsync(libraryId, Ct))!.DefaultContentRatingId);
    }

    private static LibraryService Service(Infrastructure.Persistence.MediaDbContext context, FakeMediaFileSystem fileSystem) =>
        new(context, fileSystem, new RecordingJobQueue(), new FixedTimeProvider(Now), TestAccess.Administrator(context));

    private static async Task<OperationResult> CreateAsync(
        TestDatabase database, FakeMediaFileSystem fileSystem, RecordingJobQueue queue, string name, LibraryKind kind, string folder)
    {
        await using var context = database.CreateContext();
        return await new LibraryService(context, fileSystem, queue, new FixedTimeProvider(Now), TestAccess.Administrator(context)).CreateAsync(name, kind, folder, Ct);
    }
}
