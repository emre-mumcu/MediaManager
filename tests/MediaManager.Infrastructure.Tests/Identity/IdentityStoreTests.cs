using MediaManager.Application.Users;
using MediaManager.Infrastructure.Identity;
using MediaManager.Testing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Infrastructure.Tests.Identity;

/// <summary>
/// Identity çekirdeği (İB 5.1): 2FA sırlarının korunması (ADR-0013, S7), Türkçe kullanıcı adları (ADR-0032),
/// parola ve kilitleme politikası (Architecture §5.1), rol tohumları.
/// </summary>
public sealed class IdentityStoreTests
{
    private const string Password = "uzun-bir-parola";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Authenticator_key_is_encrypted_at_rest()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await CreateUserAsync(users, "ayse");

        Assert.True((await users.ResetAuthenticatorKeyAsync(user)).Succeeded);
        var key = await users.GetAuthenticatorKeyAsync(user);

        Assert.False(string.IsNullOrEmpty(key));
        var stored = await StoredTokenAsync(database, user.Id, ProtectedUserStore.AuthenticatorKeyTokenName);
        Assert.NotEqual(key, stored);
        Assert.DoesNotContain(key!, stored, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Recovery_codes_are_hashed_and_single_use()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await CreateUserAsync(users, "ayse");

        var codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10))!.ToList();

        var stored = await StoredTokenAsync(database, user.Id, ProtectedUserStore.RecoveryCodeTokenName);
        Assert.Equal(10, codes.Count);
        Assert.All(codes, code => Assert.DoesNotContain(code, stored, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(10, await users.CountRecoveryCodesAsync(user));

        // Kullanıcının yazımındaki küçük harf ve boşluk yok sayılır; kod tek kullanımlıktır.
        var typed = " " + codes[3].ToLowerInvariant() + " ";
        Assert.True((await users.RedeemTwoFactorRecoveryCodeAsync(user, typed)).Succeeded);
        Assert.False((await users.RedeemTwoFactorRecoveryCodeAsync(user, codes[3])).Succeeded);
        Assert.False((await users.RedeemTwoFactorRecoveryCodeAsync(user, "YANLIS-KOD")).Succeeded);
        Assert.Equal(9, await users.CountRecoveryCodesAsync(user));
    }

    [Fact]
    public async Task Undecryptable_authenticator_key_is_treated_as_missing()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await CreateUserAsync(users, "ayse");
        await users.SetAuthenticationTokenAsync(user, ProtectedUserStore.InternalLoginProvider, ProtectedUserStore.AuthenticatorKeyTokenName, "bozuk-veri");

        Assert.Null(await users.GetAuthenticatorKeyAsync(user));
    }

    [Theory]
    [InlineData("İlker", "ilker")]
    [InlineData("İlker", "ILKER")]
    [InlineData("Işık", "isik")]
    [InlineData("Ayşe", "AYŞE")]
    public async Task Turkish_user_names_are_found_regardless_of_case(string created, string typed)
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await CreateUserAsync(users, created);

        Assert.Equal(user.Id, (await users.FindByNameAsync(typed))?.Id);
    }

    [Fact]
    public async Task Confusable_user_names_cannot_be_registered_twice()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await CreateUserAsync(users, "Ayşe");

        var duplicate = await users.CreateAsync(NewUser("ayse"), Password);

        Assert.Contains(duplicate.Errors, error => error.Code == nameof(IdentityErrorDescriber.DuplicateUserName));
    }

    [Theory]
    [InlineData("kisa-parola", true)]  // 11 karakter
    [InlineData("aaaaaaaaaa", true)]   // 10 karakter, kompozisyon kuralı yok
    [InlineData("123456789", false)]   // 9 karakter
    public async Task Password_policy_requires_length_only(string password, bool accepted)
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var result = await users.CreateAsync(NewUser("emre"), password);

        Assert.Equal(accepted, result.Succeeded);
        if (!accepted)
        {
            Assert.Contains(result.Errors, error => error.Code == nameof(IdentityErrorDescriber.PasswordTooShort));
        }
    }

    [Fact]
    public async Task Five_failed_attempts_lock_the_account_for_fifteen_minutes()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await CreateUserAsync(users, "emre");

        for (var attempt = 1; attempt <= IdentitySetup.MaxFailedAccessAttempts; attempt++)
        {
            Assert.False(await users.IsLockedOutAsync(user));
            await users.AccessFailedAsync(user);
        }

        Assert.True(await users.IsLockedOutAsync(user));
        var lockoutEnd = await users.GetLockoutEndDateAsync(user);
        Assert.InRange(lockoutEnd!.Value - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));
    }

    [Fact]
    public async Task Roles_are_seeded_by_the_migration()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        Assert.Equal(AppRoles.All.Order(StringComparer.Ordinal), await roles.Roles.Select(r => r.Name!).OrderBy(n => n).ToListAsync(Ct));
        Assert.NotNull(await roles.FindByNameAsync("superadmin"));
    }

    [Fact]
    public async Task Users_get_version_7_ids_and_utc_creation_time()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var user = await CreateUserAsync(users, "emre");
        Assert.True((await users.AddToRoleAsync(user, AppRoles.SuperAdmin)).Succeeded);

        await using var context = database.CreateContext();
        var stored = await context.Users.SingleAsync(u => u.Id == user.Id, Ct);
        Assert.Equal(7, stored.Id.Version);
        Assert.Equal(DateTimeKind.Utc, stored.CreatedAt.Kind);
        Assert.True(stored.IsActive);
        Assert.True(stored.CanTranscode);
        Assert.Equal(ApplicationUser.DefaultCulture, stored.PreferredCulture);
        Assert.True(await users.IsInRoleAsync(user, AppRoles.SuperAdmin));
    }

    private static ServiceProvider BuildServices(TestDatabase database)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddScoped(_ => database.CreateContext());
        services.AddMediaManagerIdentity();
        return services.BuildServiceProvider();
    }

    private static ApplicationUser NewUser(string userName) => new()
    {
        UserName = userName,
        DisplayName = userName,
        CreatedAt = DateTime.UtcNow,
    };

    private static async Task<ApplicationUser> CreateUserAsync(UserManager<ApplicationUser> users, string userName)
    {
        var user = NewUser(userName);
        var result = await users.CreateAsync(user, Password);
        Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(e => e.Code)));
        return user;
    }

    private static async Task<string> StoredTokenAsync(TestDatabase database, Guid userId, string name)
    {
        await using var context = database.CreateContext();
        return await context.UserTokens
            .Where(token => token.UserId == userId && token.LoginProvider == ProtectedUserStore.InternalLoginProvider && token.Name == name)
            .Select(token => token.Value!)
            .SingleAsync(Ct);
    }
}
