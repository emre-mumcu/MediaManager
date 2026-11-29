using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Application.Setup;
using MediaManager.Application.Users;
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
        var accounts = new FakeAccounts();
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
        var accounts = new FakeAccounts { HasUsers = true };

        var result = await CompleteAsync(database, accounts, new FakeFfmpeg(), new SetupState(), Request());

        Assert.Equal([SetupError.AlreadyCompleted], result.Errors);
        Assert.Empty(accounts.Created);
    }

    [Fact]
    public async Task Password_mismatch_and_invalid_ffmpeg_folder_create_nothing()
    {
        using var database = await TestDatabase.CreateAsync();
        var accounts = new FakeAccounts();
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

        var result = await CompleteAsync(database, new FakeAccounts(), ffmpeg, new SetupState(), Request(ffmpegDirectory: "  "));

        Assert.True(result.Succeeded);
        Assert.Equal([(string?)null], ffmpeg.Saved);
    }

    [Fact]
    public async Task Account_errors_are_returned_and_setup_stays_open()
    {
        using var database = await TestDatabase.CreateAsync();
        var accounts = new FakeAccounts { Errors = [AccountError.UserNameTaken, AccountError.PasswordTooShort] };
        var state = new SetupState();

        var result = await CompleteAsync(database, accounts, new FakeFfmpeg(), state, Request());

        Assert.False(result.Succeeded);
        Assert.Equal([AccountError.UserNameTaken, AccountError.PasswordTooShort], result.AccountErrors);
        Assert.False(state.IsCompleted);
    }

    private static SetupRequest Request(string confirm = "uzun-bir-parola", string? ffmpegDirectory = null) =>
        new("emre", "Emre", "uzun-bir-parola", confirm, "en-US", ffmpegDirectory);

    private static async Task<SetupResult> CompleteAsync(
        TestDatabase database, FakeAccounts accounts, FakeFfmpeg ffmpeg, SetupState state, SetupRequest request)
    {
        await using var context = database.CreateContext();
        return await new SetupService(context, accounts, ffmpeg, state, new FixedTimeProvider(Now)).CompleteAsync(request, Ct);
    }

    private sealed class FakeAccounts : IUserAccounts
    {
        public bool HasUsers { get; set; }

        public IReadOnlyList<AccountError> Errors { get; init; } = [];

        public List<NewUserAccount> Created { get; } = [];

        public Guid LastId { get; private set; }

        public Task<bool> AnyAsync(CancellationToken cancellationToken) => Task.FromResult(HasUsers || Created.Count > 0);

        public Task<AccountResult> CreateAsync(NewUserAccount account, CancellationToken cancellationToken)
        {
            if (Errors.Count > 0)
            {
                return Task.FromResult(new AccountResult(null, Errors));
            }

            Created.Add(account);
            LastId = Guid.CreateVersion7();
            return Task.FromResult(new AccountResult(LastId, []));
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
