using MediaManager.Application.Abstractions;
using MediaManager.Application.Libraries;
using MediaManager.Application.Users;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Application.Tests.Libraries;

/// <summary>
/// Medya kaynağı sağlık denetimi (İB 6.1; P0 §6; Architecture §6.2; Phase 6 kabul kriteri 1: USB disk çıkarılınca içerik
/// çevrimdışı görünür ve hiçbir kayıt silinmez, takılınca çevrimiçi olur ve artımlı tarama başlar).
/// </summary>
public sealed class SourceHealthServiceTests
{
    private const string UsbFolder = @"F:\USB Filmler";
    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid AdminId = Guid.CreateVersion7();
    private static readonly Guid SuperAdminId = Guid.CreateVersion7();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unplugged_disk_goes_offline_without_losing_records_and_comes_back_with_a_scan()
    {
        using var database = await TestDatabase.CreateAsync();
        var (libraryId, folderId) = await SeedAsync(database, SourceStatus.Online);
        var fileSystem = new FakeMediaFileSystem().AddFile(UsbFolder, "Film (2010).mkv");
        var queue = new RecordingJobQueue();

        fileSystem.Detach(UsbFolder);
        var offline = await CheckAsync(database, fileSystem, queue);

        Assert.Equal(new SourceCheckSummary(1, 0, 1), offline);
        await using (var context = database.CreateContext())
        {
            Assert.Equal(SourceStatus.Offline, (await context.LibraryFolders.SingleAsync(Ct)).Status);
            Assert.Equal(1, await context.MediaItems.CountAsync(Ct));
            Assert.Equal(1, await context.MediaFiles.CountAsync(Ct));
            Assert.Equal(1, await context.UserItemData.CountAsync(Ct));
        }

        Assert.Empty(queue.Enqueued);

        fileSystem.Attach(UsbFolder);
        var online = await CheckAsync(database, fileSystem, queue);

        Assert.Equal(new SourceCheckSummary(1, 1, 0), online);
        Assert.Equal([(JobKind.LibraryScan, (Guid?)libraryId)], queue.Enqueued);
        await using var check = database.CreateContext();
        var folder = await check.LibraryFolders.SingleAsync(f => f.Id == folderId, Ct);
        Assert.Equal(SourceStatus.Online, folder.Status);
        Assert.NotNull(folder.LastOnlineAt);
    }

    [Fact]
    public async Task Status_changes_notify_active_administrators_only()
    {
        using var database = await TestDatabase.CreateAsync();
        var (libraryId, _) = await SeedAsync(database, SourceStatus.Online);
        var fileSystem = new FakeMediaFileSystem().AddFile(UsbFolder, "Film (2010).mkv").Detach(UsbFolder);

        await CheckAsync(database, fileSystem, new RecordingJobQueue());

        await using var context = database.CreateContext();
        var notifications = await context.Notifications.ToListAsync(Ct);
        Assert.Equal(new[] { AdminId, SuperAdminId }.Order(), notifications.Select(n => n.UserId).Order());
        Assert.All(notifications, notification =>
        {
            Assert.Equal((NotificationType.SourceStatusChanged, SourceHealthService.OfflineMessageKey), (notification.Type, notification.MessageKey));
            Assert.Equal($"[\"Filmler\",\"{UsbFolder.Replace(@"\", @"\\", StringComparison.Ordinal)}\"]", notification.ArgsJson);
            Assert.Equal($"libraries/{libraryId}", notification.LinkUrl);
        });
    }

    [Fact]
    public async Task Unreadable_folder_is_access_denied()
    {
        using var database = await TestDatabase.CreateAsync();
        await SeedAsync(database, SourceStatus.Online);
        var fileSystem = new FakeMediaFileSystem().AddFile(UsbFolder, "Film (2010).mkv").Deny(UsbFolder);

        await CheckAsync(database, fileSystem, new RecordingJobQueue());

        await using var context = database.CreateContext();
        Assert.Equal(SourceStatus.AccessDenied, (await context.LibraryFolders.SingleAsync(Ct)).Status);
        Assert.All(await context.Notifications.ToListAsync(Ct), n => Assert.Equal(SourceHealthService.AccessDeniedMessageKey, n.MessageKey));
    }

    [Fact]
    public async Task Unchanged_or_first_known_status_does_not_notify_or_scan()
    {
        using var database = await TestDatabase.CreateAsync();
        await SeedAsync(database, SourceStatus.Unknown);
        var fileSystem = new FakeMediaFileSystem().AddFile(UsbFolder, "Film (2010).mkv");
        var queue = new RecordingJobQueue();

        await CheckAsync(database, fileSystem, queue); // Unknown → Online: ilk bilgi, bildirim yok
        await CheckAsync(database, fileSystem, queue); // değişiklik yok

        Assert.Empty(queue.Enqueued);
        await using var context = database.CreateContext();
        Assert.Equal(0, await context.Notifications.CountAsync(Ct));
        Assert.NotNull((await context.LibraryFolders.SingleAsync(Ct)).LastCheckedAt);
    }

    [Fact]
    public async Task Hanging_network_path_times_out_as_offline()
    {
        using var database = await TestDatabase.CreateAsync();
        await SeedAsync(database, SourceStatus.Online);
        using var release = new ManualResetEventSlim();
        var fileSystem = new FakeMediaFileSystem().AddFile(UsbFolder, "Film (2010).mkv").Hang(UsbFolder, release);

        try
        {
            await CheckAsync(database, fileSystem, new RecordingJobQueue(), TimeSpan.FromMilliseconds(200));
        }
        finally
        {
            release.Set();
        }

        await using var context = database.CreateContext();
        Assert.Equal(SourceStatus.Offline, (await context.LibraryFolders.SingleAsync(Ct)).Status);
    }

    [Fact]
    public void Check_interval_meets_the_sixty_second_acceptance_criterion() =>
        Assert.True(SourceHealthService.CheckInterval <= TimeSpan.FromSeconds(60));

    private static async Task<SourceCheckSummary> CheckAsync(
        TestDatabase database, IMediaFileSystem fileSystem, RecordingJobQueue queue, TimeSpan? timeout = null)
    {
        await using var context = database.CreateContext();
        var accounts = new FixedUserAccounts(
            Account(AdminId, AppRoles.Admin, active: true),
            Account(SuperAdminId, AppRoles.SuperAdmin, active: true),
            Account(Guid.CreateVersion7(), AppRoles.Admin, active: false),
            Account(Guid.CreateVersion7(), AppRoles.User, active: true));
        var service = new SourceHealthService(context, fileSystem, queue, accounts, new PassThroughWriteGate(), TimeProvider.System, NullLogger<SourceHealthService>.Instance)
        {
            ProbeTimeout = timeout ?? TimeSpan.FromSeconds(5),
        };
        return await service.CheckAllAsync(Ct);
    }

    private static UserAccountInfo Account(Guid id, string role, bool active) =>
        new(id, id.ToString("N"), "Ad", role, active, null, null, false, Now, null);

    /// <summary>USB klasöründe izleme verisi olan bir film; bildirim alacak yöneticiler veritabanında da vardır (yabancı anahtar).</summary>
    private static async Task<(Guid LibraryId, Guid FolderId)> SeedAsync(TestDatabase database, SourceStatus status)
    {
        var viewer = await database.CreateUserAsync();
        await database.CreateUserAsync(AdminId);
        await database.CreateUserAsync(SuperAdminId);
        await using var context = database.CreateContext();
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        var folder = library.AddFolder(UsbFolder, Now);
        if (status != SourceStatus.Unknown)
        {
            folder.UpdateStatus(status, Now);
        }

        var movie = new Movie(library.Id, "Film", 2010, Now);
        movie.AddFile(folder.Id, "Film (2010).mkv", 1, Now);
        context.MediaLibraries.Add(library);
        context.MediaItems.Add(movie);
        context.UserItemData.Add(new Domain.Playback.UserItemData(viewer, movie.Id));
        await context.SaveChangesAsync(Ct);
        return (library.Id, folder.Id);
    }
}
