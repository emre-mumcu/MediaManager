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
