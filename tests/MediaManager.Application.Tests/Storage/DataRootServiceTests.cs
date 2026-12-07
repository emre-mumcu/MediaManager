using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Application.Backup;
using MediaManager.Application.Setup;
using MediaManager.Application.Storage;
using MediaManager.Application.Users;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Operations;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Application.Tests.Storage;

/// <summary>Veri kökü değiştirme kuralları (ADR-0037): yetki, kilit, kurulum durumu, yol doğrulaması, izinler ve yeniden başlatma.</summary>
public sealed class DataRootServiceTests
{
    private const string Current = @"C:\ProgramData\MediaManager";
    private static readonly DateTime Now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_super_admin_changes_after_confirmation_and_the_change_is_audited()
    {
        using var database = await TestDatabase.CreateAsync();
        var superAdmin = await database.CreateUserAsync();
        var admin = await database.CreateUserAsync();
        await using var context = database.CreateContext();
        var store = new FakeStore();
        var restarter = new FakeRestarter();
        var maintenance = new FakeMaintenance();

        DataRootService Service(Guid user) => Create(context, store, user, maintenance, restarter, accounts: new FixedUserAccounts(
            User(superAdmin, AppRoles.SuperAdmin), User(admin, AppRoles.Admin)));

        Assert.False(await Service(admin).CanChangeAsync(Ct));
        Assert.Equal(DataRootError.Forbidden, await Service(admin).ChangeAsync(@"D:\Veri", confirmed: true, Ct));
        Assert.Equal(DataRootError.ConfirmationRequired, await Service(superAdmin).ChangeAsync(@"D:\Veri", confirmed: false, Ct));
        Assert.Empty(store.Selected);

        Assert.Null(await Service(superAdmin).ChangeAsync(@" D:\Veri\ ", confirmed: true, Ct));

        Assert.Equal([@"D:\Veri"], store.Selected);
        Assert.Equal([(@"D:\Veri", true)], store.Prepared);
        Assert.True(maintenance.IsActive);
        await restarter.Restarted.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        var audit = await context.AuditLog.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((AuditActions.DataRootChanged, superAdmin), (audit.Action, audit.UserId));
        Assert.Contains("D:\\\\Veri", audit.DetailsJson, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Veri", DataRootError.NotAbsolute)]
    [InlineData("", DataRootError.NotAbsolute)]
    [InlineData(@"\\NAS\Veri", DataRootError.NetworkPath)]
    [InlineData(@"c:\programdata\mediamanager\", DataRootError.SameAsCurrent)]
    [InlineData(@"D:\Medya\Filmler\Veri", DataRootError.OverlapsLibrary)]
    [InlineData(@"D:\Medya", DataRootError.OverlapsLibrary)]
    [InlineData(@"D:\Dolu", DataRootError.NotEmpty)]
    [InlineData(@"D:\Kilitli", DataRootError.NotWritable)]
    public async Task Invalid_targets_are_rejected_without_changes(string path, DataRootError expected)
    {
        using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        library.AddFolder(@"D:\Medya\Filmler", Now);
        context.MediaLibraries.Add(library);
        await context.SaveChangesAsync(Ct);
        var store = new FakeStore();
        store.Contents[@"D:\Dolu"] = DataRootContent.Other;
        store.Unwritable.Add(@"D:\Kilitli");
        var maintenance = new FakeMaintenance();

        Assert.Equal(expected, await Create(context, store, Guid.Empty, maintenance, new FakeRestarter()).ChangeDuringSetupAsync(path, Ct));

        Assert.Empty(store.Selected);
        Assert.False(maintenance.IsActive);
    }

    [Fact]
    public async Task Existing_data_keeps_its_permissions_and_setup_change_needs_incomplete_setup()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var store = new FakeStore();
        store.Contents[@"E:\EskiVeri"] = DataRootContent.MediaManagerData;

        Assert.Null(await Create(context, store, Guid.Empty, new FakeMaintenance(), new FakeRestarter()).ChangeDuringSetupAsync(@"E:\EskiVeri", Ct));
        Assert.Equal([(@"E:\EskiVeri", false)], store.Prepared);

        context.ServerSettings.Add(new ServerSetting(SetupService.CompletedAtKey, "\"test\"", Now, updatedByUserId: null));
        await context.SaveChangesAsync(Ct);
        Assert.Equal(
            DataRootError.SetupCompleted,
            await Create(context, store, Guid.Empty, new FakeMaintenance(), new FakeRestarter()).ChangeDuringSetupAsync(@"F:\Yeni", Ct));
    }

    [Fact]
    public async Task Configured_root_is_locked()
    {
        using var database = await TestDatabase.CreateAsync();
        var superAdmin = await database.CreateUserAsync();
        await using var context = database.CreateContext();
        var store = new FakeStore();
        var service = Create(context, store, superAdmin, new FakeMaintenance(), new FakeRestarter(),
            new FixedUserAccounts(User(superAdmin, AppRoles.SuperAdmin)), DataRootSource.Configuration);

        Assert.False(await service.CanChangeAsync(Ct));
        Assert.Equal(DataRootError.Locked, await service.ChangeAsync(@"D:\Veri", confirmed: true, Ct));
        Assert.Equal(DataRootError.Locked, await service.ChangeDuringSetupAsync(@"D:\Veri", Ct));
        Assert.Empty(store.Selected);
    }

    [Fact]
    public async Task Candidates_list_current_history_and_default_once()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var store = new FakeStore { HistoryPaths = [@"D:\Veri", @"c:\programdata\mediamanager", @"E:\Eski"] };
        store.Contents[@"E:\Eski"] = DataRootContent.MediaManagerData;

        var candidates = Create(context, store, Guid.Empty, new FakeMaintenance(), new FakeRestarter(), location: new DataRootLocation(
            @"D:\Veri", Current, Path.Combine(Current, "location.json"), DataRootSource.Selected)).Candidates();

        Assert.Equal([@"D:\Veri", @"c:\programdata\mediamanager", @"E:\Eski"], candidates.Select(c => c.Path));
        Assert.True(candidates[0].IsCurrent);
        Assert.Equal(DataRootContent.MediaManagerData, candidates[2].Content);
    }

    private static DataRootService Create(
        IMediaDbContext context,
        FakeStore store,
        Guid user,
        FakeMaintenance maintenance,
        FakeRestarter restarter,
        IUserAccounts? accounts = null,
        DataRootSource source = DataRootSource.Default,
        DataRootLocation? location = null) => new(
            location ?? new DataRootLocation(Current, Current, Path.Combine(Current, "location.json"), source),
            store,
            context,
            accounts ?? new FixedUserAccounts(),
            new FixedCurrentUser(user),
            new SetupService(context, accounts ?? new FixedUserAccounts(), null!, new SetupState(), new FixedTimeProvider(Now)),
            maintenance,
            restarter,
            TimeProvider.System,
            NullLogger<DataRootService>.Instance);

    private static UserAccountInfo User(Guid id, string role) => new(id, role, role, role, true, null, null, false, Now, null);

    private sealed class FakeStore : IDataRootStore
    {
        public Dictionary<string, DataRootContent> Contents { get; } = new(StringComparer.OrdinalIgnoreCase);

        public HashSet<string> Unwritable { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Selected { get; } = [];

        public List<(string Path, bool Restrict)> Prepared { get; } = [];

        public IReadOnlyList<string> HistoryPaths { get; init; } = [];

        public DataRootContent Inspect(string path) => Contents.GetValueOrDefault(path, DataRootContent.Missing);

        public bool IsNetworkPath(string path) => path.StartsWith(@"\\", StringComparison.Ordinal);

        public bool TryPrepare(string path, bool restrictPermissions)
        {
            if (Unwritable.Contains(path))
            {
                return false;
            }

            Prepared.Add((path, restrictPermissions));
            return true;
        }

        public IReadOnlyList<string> History() => HistoryPaths;

        public void Select(string path) => Selected.Add(path);

        public FolderListing Browse(string? path) => new(path, null, [], Unavailable: false);
    }

    private sealed class FakeMaintenance : IMaintenanceMode
    {
        public bool IsActive { get; private set; }

        public void Enter() => IsActive = true;

        public void Exit() => IsActive = false;
    }

    private sealed class FakeRestarter : IApplicationRestarter
    {
        public TaskCompletionSource Restarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Restart() => Restarted.TrySetResult();
    }
}
