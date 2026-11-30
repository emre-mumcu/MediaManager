using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Application.Setup;
using MediaManager.Application.Users;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Playback;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Tests.Setup;

/// <summary>İlk kurulum (İB 5.2, Architecture §5.6).</summary>
public sealed class SetupServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Completing_setup_creates_super_admin_and_stores_settings_once()
    {
        using var database = await TestDatabase.CreateAsync();
        var accounts = new FakeAccounts(database);
        var ffmpeg = new FakeFfmpeg { ValidDirectory = @"C:\FFmpeg\bin" };
        var state = new SetupState();

        var result = await CompleteAsync(database, accounts, ffmpeg, state, Request(ffmpegDirectory: @" C:\FFmpeg\bin "));

        Assert.True(result.Succeeded);
        var created = Assert.Single(accounts.Created);
        Assert.Equal((AppRoles.SuperAdmin, "en-US", "emre"), (created.Role, created.Culture, created.UserName));
        Assert.Equal([@"C:\FFmpeg\bin"], ffmpeg.Saved);
        Assert.True(state.IsCompleted);
        Assert.Equal("en-US", state.DefaultCulture);

        await using var context = database.CreateContext();
        Assert.Equal(2, await context.ServerSettings.CountAsync(Ct));
        var audit = await context.AuditLog.SingleAsync(Ct);
        Assert.Equal((AuditActions.SetupCompleted, accounts.LastId), (audit.Action, audit.UserId));

        // Tamamlanma kalıcıdır: yeni bir süreç (boş önbellek) de tamamlanmış görür.
        await using var fresh = database.CreateContext();
        var reloaded = new SetupService(fresh, accounts, ffmpeg, new SetupState(), new FixedTimeProvider(Now));
        Assert.True(await reloaded.IsCompletedAsync(Ct));
        Assert.Equal("en-US", await reloaded.GetDefaultCultureAsync(Ct));

        var second = await CompleteAsync(database, accounts, ffmpeg, new SetupState(), Request());
        Assert.Equal([SetupError.AlreadyCompleted], second.Errors);
        Assert.Single(accounts.Created);
    }

    [Fact]
    public async Task Existing_users_block_setup_even_without_the_completion_record()
    {
        using var database = await TestDatabase.CreateAsync();
        var accounts = new FakeAccounts(database) { HasUsers = true };

        var result = await CompleteAsync(database, accounts, new FakeFfmpeg(), new SetupState(), Request());

        Assert.Equal([SetupError.AlreadyCompleted], result.Errors);
        Assert.Empty(accounts.Created);
    }

    [Fact]
    public async Task Password_mismatch_and_invalid_ffmpeg_folder_create_nothing()
    {
        using var database = await TestDatabase.CreateAsync();
        var accounts = new FakeAccounts(database);
        var ffmpeg = new FakeFfmpeg { ValidDirectory = @"C:\FFmpeg\bin" };

        var mismatch = await CompleteAsync(database, accounts, ffmpeg, new SetupState(), Request(confirm: "baska-bir-parola"));
        var badFolder = await CompleteAsync(database, accounts, ffmpeg, new SetupState(), Request(ffmpegDirectory: @"D:\Yok"));

        Assert.Equal([SetupError.PasswordMismatch], mismatch.Errors);
        Assert.Equal([SetupError.FfmpegNotFound], badFolder.Errors);
        Assert.Empty(accounts.Created);
        Assert.Empty(ffmpeg.Saved);
        await using var context = database.CreateContext();
        Assert.Equal(0, await context.ServerSettings.CountAsync(Ct));
    }

    [Fact]
    public async Task Empty_ffmpeg_folder_means_path_and_does_not_block_setup()
    {
        using var database = await TestDatabase.CreateAsync();
        var ffmpeg = new FakeFfmpeg();

        var result = await CompleteAsync(database, new FakeAccounts(database), ffmpeg, new SetupState(), Request(ffmpegDirectory: "  "));

        Assert.True(result.Succeeded);
        Assert.Equal([(string?)null], ffmpeg.Saved);
    }

    [Fact]
    public async Task Account_errors_are_returned_and_setup_stays_open()
    {
        using var database = await TestDatabase.CreateAsync();
        var accounts = new FakeAccounts(database) { Errors = [AccountError.UserNameTaken, AccountError.PasswordTooShort] };
        var state = new SetupState();

        var result = await CompleteAsync(database, accounts, new FakeFfmpeg(), state, Request());

        Assert.False(result.Succeeded);
        Assert.Equal([AccountError.UserNameTaken, AccountError.PasswordTooShort], result.AccountErrors);
        Assert.False(state.IsCompleted);
    }

    [Fact]
    public async Task Setup_moves_the_legacy_development_users_watch_data_to_the_new_admin()
    {
        using var database = await TestDatabase.CreateAsync();
        await SeedLegacyWatchDataAsync(database);
        var accounts = new FakeAccounts(database);

        Assert.True((await CompleteAsync(database, accounts, new FakeFfmpeg(), new SetupState(), Request())).Succeeded);

        await using var context = database.CreateContext();
        Assert.Equal(accounts.LastId, (await context.UserItemData.SingleAsync(Ct)).UserId);
    }

    [Fact]
    public async Task Startup_adopts_legacy_watch_data_when_an_admin_already_exists()
    {
        using var database = await TestDatabase.CreateAsync();
        await SeedLegacyWatchDataAsync(database);
        var accounts = new FakeAccounts(database);
        await accounts.CreateAsync(new NewUserAccount("emre", "Emre", "uzun-bir-parola", "tr-TR", AppRoles.SuperAdmin), Ct);

        await using (var context = database.CreateContext())
        {
            await new SetupService(context, accounts, new FakeFfmpeg(), new SetupState(), new FixedTimeProvider(Now)).AdoptLegacyDevelopmentDataAsync(Ct);
        }

        await using var check = database.CreateContext();
        Assert.Equal(accounts.LastId, (await check.UserItemData.SingleAsync(Ct)).UserId);
    }

    /// <summary>Phase 3'teki geçici yerel kullanıcının izleme verisi (kullanıcı satırı yalnızca yabancı anahtar için).</summary>
    private static async Task SeedLegacyWatchDataAsync(TestDatabase database)
    {
        await database.CreateUserAsync(LegacyDevelopmentUser.Id);
        await using var context = database.CreateContext();
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now.UtcDateTime);
        var folder = library.AddFolder(@"D:\Filmler", Now.UtcDateTime);
        var movie = new Movie(library.Id, "Film", 2020, Now.UtcDateTime);
        movie.AddFile(folder.Id, "Film.mkv", 1, Now.UtcDateTime);
        context.MediaLibraries.Add(library);
        context.MediaItems.Add(movie);
        context.UserItemData.Add(new UserItemData(LegacyDevelopmentUser.Id, movie.Id));
        await context.SaveChangesAsync(Ct);
    }

    private static SetupRequest Request(string confirm = "uzun-bir-parola", string? ffmpegDirectory = null) =>
        new("emre", "Emre", "uzun-bir-parola", confirm, "en-US", ffmpegDirectory);

    private static async Task<SetupResult> CompleteAsync(
        TestDatabase database, FakeAccounts accounts, FakeFfmpeg ffmpeg, SetupState state, SetupRequest request)
    {
        await using var context = database.CreateContext();
        return await new SetupService(context, accounts, ffmpeg, state, new FixedTimeProvider(Now)).CompleteAsync(request, Ct);
    }

    /// <summary>Hesap oluşturmayı taklit eder; denetim kaydı ve veri aktarımının yabancı anahtarı için gerçek bir kullanıcı satırı ekler.</summary>
    private sealed class FakeAccounts(TestDatabase database) : IUserAccounts
    {
        public bool HasUsers { get; set; }

        public IReadOnlyList<AccountError> Errors { get; init; } = [];

        public List<NewUserAccount> Created { get; } = [];

        public Guid LastId { get; private set; }

        public Task<bool> AnyAsync(CancellationToken cancellationToken) => Task.FromResult(HasUsers || Created.Count > 0);

        public Task<Guid?> FirstInRoleAsync(string role, CancellationToken cancellationToken) =>
            Task.FromResult(Created.Count > 0 ? (Guid?)LastId : null);

        public Task<IReadOnlyList<AccountError>> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken) =>
            throw new NotSupportedException("Kurulum testlerinde kullanılmaz.");

        public Task<IReadOnlyList<UserAccountInfo>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<UserAccountInfo?> FindAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<UserAccountInfo?> FindByUserNameAsync(string userName, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<AccountError>> UpdateAsync(Guid userId, UserAccountUpdate update, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<AccountError>> SetTemporaryPasswordAsync(Guid userId, string password, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<MediaManager.Application.Security.AccessProfile?> GetAccessProfileAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException("Kurulum testlerinde kullanılmaz.");

        public async Task<AccountResult> CreateAsync(NewUserAccount account, CancellationToken cancellationToken)
        {
            if (Errors.Count > 0)
            {
                return new AccountResult(null, Errors);
            }

            Created.Add(account);
            LastId = await database.CreateUserAsync();
            return new AccountResult(LastId, []);
        }
    }

    private sealed class FakeFfmpeg : IFfmpegConfiguration
    {
        public string? ValidDirectory { get; init; }

        public List<string?> Saved { get; } = [];

        public Task<FfmpegCheck> GetCurrentAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new FfmpegCheck(false, null, null));

        public Task<FfmpegCheck> CheckAsync(string? directory, CancellationToken cancellationToken) =>
            Task.FromResult(new FfmpegCheck(string.Equals(directory, ValidDirectory, StringComparison.OrdinalIgnoreCase), directory, "9.0.2"));

        public Task<FfmpegCheck> SaveAsync(string? directory, CancellationToken cancellationToken)
        {
            Saved.Add(directory);
            return CheckAsync(directory, cancellationToken);
        }
    }
}
