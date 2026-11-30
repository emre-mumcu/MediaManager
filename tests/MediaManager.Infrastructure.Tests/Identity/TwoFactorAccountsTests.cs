using MediaManager.Application.Abstractions;
using MediaManager.Application.Users;
using MediaManager.Infrastructure.Identity;
using MediaManager.Testing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Infrastructure.Tests.Identity;

/// <summary>TOTP 2FA işlemleri (İB 5.6, Architecture §5.3, ADR-0013).</summary>
public sealed class TwoFactorAccountsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Setup_key_is_stable_until_enabled_and_wrong_codes_do_not_enable()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var (twoFactor, userId) = await CreateUserAsync(scope);

        var key = await twoFactor.GetOrCreateSetupKeyAsync(userId, Ct);

        Assert.Equal(key, await twoFactor.GetOrCreateSetupKeyAsync(userId, Ct));
        Assert.False(await twoFactor.EnableAsync(userId, "000000", Ct));
        Assert.Equal(new TwoFactorStatus(false, 0), await twoFactor.GetStatusAsync(userId, Ct));
    }

    [Fact]
    public async Task Correct_code_enables_two_factor_renews_the_stamp_and_recovery_codes_can_be_redeemed_once()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var (twoFactor, userId) = await CreateUserAsync(scope);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var stamp = (await users.FindByIdAsync(userId.ToString()))!.SecurityStamp;
        var key = await twoFactor.GetOrCreateSetupKeyAsync(userId, Ct);

        Assert.True(await twoFactor.EnableAsync(userId, Totp.Compute(key, DateTimeOffset.UtcNow), Ct));
        var codes = await twoFactor.GenerateRecoveryCodesAsync(userId, 10, Ct);

        Assert.Equal(new TwoFactorStatus(true, 10), await twoFactor.GetStatusAsync(userId, Ct));
        var user = (await users.FindByIdAsync(userId.ToString()))!;
        Assert.NotEqual(stamp, user.SecurityStamp);
        Assert.Equal(10, codes.Distinct(StringComparer.Ordinal).Count());
        Assert.True((await users.RedeemTwoFactorRecoveryCodeAsync(user, codes[0].ToLowerInvariant())).Succeeded);
        Assert.False((await users.RedeemTwoFactorRecoveryCodeAsync(user, codes[0])).Succeeded);
        Assert.Equal(9, (await twoFactor.GetStatusAsync(userId, Ct)).RecoveryCodesLeft);
    }

    [Fact]
    public async Task Disable_removes_the_key_and_recovery_codes()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var (twoFactor, userId) = await CreateUserAsync(scope);
        var key = await twoFactor.GetOrCreateSetupKeyAsync(userId, Ct);
        await twoFactor.EnableAsync(userId, Totp.Compute(key, DateTimeOffset.UtcNow), Ct);
        await twoFactor.GenerateRecoveryCodesAsync(userId, 10, Ct);

        await twoFactor.DisableAsync(userId, Ct);

        Assert.Equal(new TwoFactorStatus(false, 0), await twoFactor.GetStatusAsync(userId, Ct));
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(userId.ToString()))!;
        Assert.Null(await users.GetAuthenticatorKeyAsync(user));
        Assert.Equal(0, await users.CountRecoveryCodesAsync(user));
        Assert.NotEqual(key, await twoFactor.GetOrCreateSetupKeyAsync(userId, Ct)); // yeniden kurulumda yeni anahtar
    }

    [Fact]
    public void Qr_code_is_a_self_contained_scalable_svg()
    {
        var svg = new QrCodes().ToSvg("otpauth://totp/Test:ali?secret=ABCDEFGHIJKLMNOP&issuer=Test");

        Assert.StartsWith("<svg", svg.TrimStart(), StringComparison.Ordinal);
        Assert.Contains("viewBox", svg, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", svg, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("http://", svg.Replace("http://www.w3.org/2000/svg", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain("href", svg, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<(ITwoFactorAccounts TwoFactor, Guid UserId)> CreateUserAsync(AsyncServiceScope scope)
    {
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccounts>();
        var result = await accounts.CreateAsync(new NewUserAccount("ali", "Ali", "uzun-bir-parola", "tr-TR", AppRoles.User), Ct);
        return (scope.ServiceProvider.GetRequiredService<ITwoFactorAccounts>(), result.UserId!.Value);
    }

    private static ServiceProvider BuildServices(TestDatabase database)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped(_ => database.CreateContext());
        services.AddMediaManagerIdentity();
        services.AddScoped<IUserAccounts, UserAccounts>();
        return services.BuildServiceProvider();
    }
}
