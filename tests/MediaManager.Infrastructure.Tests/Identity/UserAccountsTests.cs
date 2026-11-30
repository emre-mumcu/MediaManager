using MediaManager.Application.Abstractions;
using MediaManager.Application.Users;
using MediaManager.Infrastructure.Identity;
using MediaManager.Testing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Infrastructure.Tests.Identity;

/// <summary>Identity hatalarının dile bağımsız hesap hatalarına çevrilmesi (İB 5.2, ADR-0031).</summary>
public sealed class UserAccountsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Creates_user_with_role_culture_and_trimmed_names()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccounts>();

        Assert.False(await accounts.AnyAsync(Ct));
        var result = await accounts.CreateAsync(new NewUserAccount(" emre ", " Emre Mumcu ", "uzun-bir-parola", "de-DE", AppRoles.SuperAdmin), Ct);

        Assert.True(result.Succeeded);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(result.UserId!.Value.ToString());
        Assert.Equal(("emre", "Emre Mumcu", "de-DE"), (user!.UserName, user.DisplayName, user.PreferredCulture));
        Assert.True(await users.IsInRoleAsync(user, AppRoles.SuperAdmin));
        Assert.True(await accounts.AnyAsync(Ct));
    }

    [Theory]
    [InlineData("iki kelime", "Ad", "uzun-bir-parola", AccountError.UserNameInvalid)]
    [InlineData("  ", "Ad", "uzun-bir-parola", AccountError.UserNameInvalid)]
    [InlineData("emre", "  ", "uzun-bir-parola", AccountError.DisplayNameInvalid)]
    [InlineData("emre", "Ad", "kisa", AccountError.PasswordTooShort)]
    public async Task Invalid_input_is_reported_as_codes(string userName, string displayName, string password, AccountError expected)
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccounts>();

        var result = await accounts.CreateAsync(new NewUserAccount(userName, displayName, password, "tr-TR", AppRoles.User), Ct);

        Assert.False(result.Succeeded);
        Assert.Contains(expected, result.Errors);
        Assert.False(await accounts.AnyAsync(Ct));
    }

    [Fact]
    public async Task Taken_or_confusable_user_name_is_reported()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccounts>();
        await accounts.CreateAsync(new NewUserAccount("Ayşe", "Ayşe", "uzun-bir-parola", "tr-TR", AppRoles.User), Ct);

        var duplicate = await accounts.CreateAsync(new NewUserAccount("AYSE", "Ayse", "uzun-bir-parola", "tr-TR", AppRoles.User), Ct);

        Assert.Equal([AccountError.UserNameTaken], duplicate.Errors);
    }

    [Fact]
    public async Task Created_user_keeps_management_and_parental_settings_and_is_listed_with_its_role()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccounts>();
        var parent = (await accounts.CreateAsync(new NewUserAccount("anne", "Anne", "uzun-bir-parola", "tr-TR", AppRoles.FamilyAdmin), Ct)).UserId!.Value;

        var child = await accounts.CreateAsync(
            new NewUserAccount("cocuk", "Çocuk", "uzun-bir-parola", "tr-TR", AppRoles.Child)
            {
                ManagedByUserId = parent,
                MaxContentRatingAge = 7,
                HideUnratedContent = true,
                MustChangePassword = true,
            },
            Ct);

        var info = await accounts.FindAsync(child.UserId!.Value, Ct);
        Assert.NotNull(info);
        Assert.Equal((AppRoles.Child, parent, 7, true, true), (info.Role, info.ManagedByUserId, info.MaxContentRatingAge, info.HideUnratedContent, info.IsActive));
        Assert.Equal([AppRoles.FamilyAdmin, AppRoles.Child], (await accounts.ListAsync(Ct)).OrderBy(u => u.CreatedAt).Select(u => u.Role));
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True((await users.FindByIdAsync(child.UserId.Value.ToString()))!.MustChangePassword);
    }

    [Fact]
    public async Task Update_changes_role_and_renews_the_security_stamp_when_role_or_activity_changes()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccounts>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var id = (await accounts.CreateAsync(new NewUserAccount("ali", "Ali", "uzun-bir-parola", "tr-TR", AppRoles.User), Ct)).UserId!.Value;
        var stamp = (await users.FindByIdAsync(id.ToString()))!.SecurityStamp;

        Assert.Empty(await accounts.UpdateAsync(id, new UserAccountUpdate(" Ali Veli ", AppRoles.User, true, null, 13, false), Ct));
        Assert.Equal(stamp, (await users.FindByIdAsync(id.ToString()))!.SecurityStamp);

        Assert.Empty(await accounts.UpdateAsync(id, new UserAccountUpdate("Ali Veli", AppRoles.Admin, true, null, null, false), Ct));
        var promoted = (await accounts.FindAsync(id, Ct))!;
        Assert.Equal(("Ali Veli", AppRoles.Admin), (promoted.DisplayName, promoted.Role));
        var afterRole = (await users.FindByIdAsync(id.ToString()))!.SecurityStamp;
        Assert.NotEqual(stamp, afterRole);

        Assert.Empty(await accounts.UpdateAsync(id, new UserAccountUpdate("Ali Veli", AppRoles.Admin, false, null, null, false), Ct));
        Assert.False((await accounts.FindAsync(id, Ct))!.IsActive);
        Assert.NotEqual(afterRole, (await users.FindByIdAsync(id.ToString()))!.SecurityStamp);

        Assert.Equal([AccountError.DisplayNameInvalid], await accounts.UpdateAsync(id, new UserAccountUpdate("  ", AppRoles.Admin, false, null, null, false), Ct));
        Assert.Equal([AccountError.NotFound], await accounts.UpdateAsync(Guid.CreateVersion7(), new UserAccountUpdate("X", AppRoles.User, true, null, null, false), Ct));
    }

    [Fact]
    public async Task Temporary_password_replaces_the_old_one_unlocks_and_forces_a_change()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccounts>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var id = (await accounts.CreateAsync(new NewUserAccount("ali", "Ali", "uzun-bir-parola", "tr-TR", AppRoles.User), Ct)).UserId!.Value;
        var user = (await users.FindByIdAsync(id.ToString()))!;
        await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(10));

        Assert.Equal([AccountError.PasswordTooShort], await accounts.SetTemporaryPasswordAsync(id, "kisa", Ct));
        Assert.Empty(await accounts.SetTemporaryPasswordAsync(id, "Gecici-Parola-99", Ct));

        user = (await users.FindByIdAsync(id.ToString()))!;
        Assert.False(await users.CheckPasswordAsync(user, "uzun-bir-parola"));
        Assert.True(await users.CheckPasswordAsync(user, "Gecici-Parola-99"));
        Assert.True(user.MustChangePassword);
        Assert.False(await users.IsLockedOutAsync(user));
    }

    [Fact]
    public async Task Delete_removes_the_account()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = BuildServices(database);
        await using var scope = services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccounts>();
        var id = (await accounts.CreateAsync(new NewUserAccount("ali", "Ali", "uzun-bir-parola", "tr-TR", AppRoles.User), Ct)).UserId!.Value;

        await accounts.DeleteAsync(id, Ct);
        await accounts.DeleteAsync(id, Ct); // ikinci çağrı sessizce geçer

        Assert.Null(await accounts.FindAsync(id, Ct));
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
