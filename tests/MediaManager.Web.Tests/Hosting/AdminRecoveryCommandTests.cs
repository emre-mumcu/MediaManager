using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Application.Users;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Identity;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using MediaManager.Web.Hosting;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Hosting;

/// <summary>
/// <c>reset-admin</c> komut satırı aracı (İB 5.7; P0 §5; Architecture §5.7; Phase 5 kabul kriteri 8). Araç, çalışan bir test
/// sunucusunun veritabanı üzerinde çalıştırılır (sunucu açıkken kullanılabilirlik).
/// </summary>
public sealed class AdminRecoveryCommandTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(new[] { "--list" }, true)]
    [InlineData(new[] { "--user", "emre" }, true)]
    [InlineData(new[] { "--user", "emre", "--MediaManager:Storage:DataRoot=D:\\Veri" }, true)]
    [InlineData(new string[0], false)]
    [InlineData(new[] { "--user" }, false)]
    [InlineData(new[] { "--list", "--user", "emre" }, false)]
    [InlineData(new[] { "--sil", "emre" }, false)]
    public void Arguments_are_parsed_strictly(string[] args, bool valid)
    {
        var options = AdminRecoveryCommand.Parse(args);

        Assert.Equal(valid, options.IsValid);
        Assert.All(options.ConfigurationArgs, arg => Assert.Contains('=', arg));
    }

    [Fact]
    public async Task Without_windows_administrator_rights_the_exit_code_is_two_and_nothing_changes()
    {
        using var factory = new MediaManagerWebFactory();
        _ = factory.Services;

        var (exitCode, _) = await RunAsync(factory.DataRoot, elevated: false, "--user", MediaManagerWebFactory.TestUserName);

        Assert.Equal(AdminRecoveryCommand.NotElevatedExitCode, exitCode);
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<MediaDbContext>().AuditLog.AnyAsync(a => a.Actor == AuditActor.Cli, Ct));
    }

    [Fact]
    public async Task Invalid_usage_and_a_missing_database_fail_without_creating_anything()
    {
        using var empty = new TemporaryDirectory("mm-cli-");

        Assert.Equal(AdminRecoveryCommand.FailedExitCode, (await RunAsync(empty.Path, elevated: true)).ExitCode);
        Assert.Equal(AdminRecoveryCommand.FailedExitCode, (await RunAsync(empty.Path, elevated: true, "--list")).ExitCode);
        Assert.Empty(Directory.GetFiles(empty.Path, "*.db", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Reset_gives_a_temporary_password_and_clears_two_factor_lockout_and_sessions()
    {
        using var factory = new MediaManagerWebFactory();
        _ = factory.Services;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var twoFactor = scope.ServiceProvider.GetRequiredService<ITwoFactorAccounts>();
            var key = await twoFactor.GetOrCreateSetupKeyAsync(factory.TestUserId, Ct);
            Assert.True(await twoFactor.EnableAsync(factory.TestUserId, Totp.Compute(key, DateTimeOffset.UtcNow), Ct));
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await users.SetLockoutEndDateAsync((await users.FindByIdAsync(factory.TestUserId.ToString()))!, DateTimeOffset.UtcNow.AddMinutes(15));
            await scope.ServiceProvider.GetRequiredService<Application.Accounts.SessionService>()
                .StartAsync(factory.TestUserId, new Application.Accounts.ClientInfo(null, null, null), Ct);
        }

        var (exitCode, output) = await RunAsync(factory.DataRoot, elevated: true, "--user", MediaManagerWebFactory.TestUserName.ToUpperInvariant());

        Assert.Equal(AdminRecoveryCommand.SucceededExitCode, exitCode);
        var password = output.TrimEnd().Split([' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries)[^1];
        Assert.Equal(SecretCodes.TemporaryPasswordLength, password.Length);

        await using var check = factory.Services.CreateAsyncScope();
        var manager = check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await manager.FindByIdAsync(factory.TestUserId.ToString()))!;
        Assert.True(await manager.CheckPasswordAsync(user, password));
        Assert.False(await manager.CheckPasswordAsync(user, MediaManagerWebFactory.TestPassword));
        Assert.True(user.MustChangePassword);
        Assert.False(user.TwoFactorEnabled);
        Assert.False(await manager.IsLockedOutAsync(user));
        var db = check.ServiceProvider.GetRequiredService<MediaDbContext>();
        Assert.True(await db.UserSessions.AllAsync(s => s.RevokedAt != null, Ct));
        var audit = await db.AuditLog.SingleAsync(a => a.Action == AuditActions.AdminRecovered, Ct);
        Assert.Equal((AuditActor.Cli, factory.TestUserId.ToString()), (audit.Actor, audit.TargetId));
        Assert.DoesNotContain(password, audit.DetailsJson ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_super_administrators_can_be_reset_and_list_shows_them()
    {
        using var factory = new MediaManagerWebFactory();
        await factory.CreateUserAsync("ayse", AppRoles.Admin);

        var (listCode, list) = await RunAsync(factory.DataRoot, elevated: true, "--list");
        var (adminCode, _) = await RunAsync(factory.DataRoot, elevated: true, "--user", "ayse");
        var (missingCode, _) = await RunAsync(factory.DataRoot, elevated: true, "--user", "olmayan");

        Assert.Equal(AdminRecoveryCommand.SucceededExitCode, listCode);
        Assert.Contains("  " + MediaManagerWebFactory.TestUserName, list, StringComparison.Ordinal);
        Assert.DoesNotContain("ayse", list, StringComparison.Ordinal);
        Assert.Equal(AdminRecoveryCommand.FailedExitCode, adminCode);
        Assert.Equal(AdminRecoveryCommand.FailedExitCode, missingCode);
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<MediaDbContext>().AuditLog.AnyAsync(a => a.Actor == AuditActor.Cli, Ct));
    }

    private static async Task<(int ExitCode, string Output)> RunAsync(string dataRoot, bool elevated, params string[] args)
    {
        using var output = new StringWriter();
        var exitCode = await AdminRecoveryCommand.RunAsync([.. args, $"--MediaManager:Storage:DataRoot={dataRoot}"], () => elevated, output);
        return (exitCode, output.ToString());
    }
}
