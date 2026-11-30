using MediaManager.Application.Abstractions;
using MediaManager.Application.Users;
using MediaManager.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Infrastructure.Identity;

/// <summary>
/// Identity çekirdeği (Architecture §5.1): kullanıcı ve rol depoları, parola ve kilitleme politikası.
/// Oturum açma (SignInManager) burada, kimlik çerezi Web katmanında yapılandırılır (İB 5.3).
/// </summary>
internal static class IdentitySetup
{
    internal const int MinimumPasswordLength = AccountLimits.MinimumPasswordLength;
    internal const int MaxFailedAccessAttempts = AccountLimits.MaxFailedAccessAttempts;
    internal static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(AccountLimits.LockoutMinutes);

    public static IServiceCollection AddMediaManagerIdentity(this IServiceCollection services)
    {
        services.AddIdentityCore<ApplicationUser>(ConfigureOptions)
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<MediaDbContext>()
            .AddUserStore<ProtectedUserStore>()
            .AddSignInManager<ApplicationSignInManager>()
            .AddTokenProvider<AuthenticatorTokenProvider<ApplicationUser>>(TokenOptions.DefaultAuthenticatorProvider)
            .AddClaimsPrincipalFactory<ApplicationClaimsPrincipalFactory>();

        services.AddSingleton<ILookupNormalizer, TurkishLookupNormalizer>();
        services.AddScoped<ISignInService, SignInService>();
        services.AddScoped<ITwoFactorAccounts, TwoFactorAccounts>();
        services.AddSingleton<IQrCodes, QrCodes>();
        return services;
    }

    internal static void ConfigureOptions(IdentityOptions options)
    {
        options.Password.RequiredLength = MinimumPasswordLength;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredUniqueChars = 1;

        options.Lockout.MaxFailedAccessAttempts = MaxFailedAccessAttempts;
        options.Lockout.DefaultLockoutTimeSpan = LockoutDuration;
        options.Lockout.AllowedForNewUsers = true;

        // E-posta yok (çevrimdışı sistem); kullanıcı adında Türkçe harfler ve boşluk dışı her karakter serbest.
        options.User.RequireUniqueEmail = false;
        options.User.AllowedUserNameCharacters = string.Empty;
        options.SignIn.RequireConfirmedAccount = false;
        options.SignIn.RequireConfirmedEmail = false;
    }
}
