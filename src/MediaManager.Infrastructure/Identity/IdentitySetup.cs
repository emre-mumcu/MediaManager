using MediaManager.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Infrastructure.Identity;

/// <summary>
/// Identity çekirdeği (Architecture §5.1): kullanıcı ve rol depoları, parola ve kilitleme politikası.
/// Çerez ve oturum açma (SignInManager) İB 5.3'te Web katmanında eklenir.
/// </summary>
internal static class IdentitySetup
{
    /// <summary>NIST 800-63B: uzunluk yeterli, kompozisyon kuralı yok; yaygın parola listesi kullanılmaz (kullanıcı kararı).</summary>
    internal const int MinimumPasswordLength = 10;
    internal const int MaxFailedAccessAttempts = 5;
    internal static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public static IServiceCollection AddMediaManagerIdentity(this IServiceCollection services)
    {
        services.AddIdentityCore<ApplicationUser>(ConfigureOptions)
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<MediaDbContext>()
            .AddUserStore<ProtectedUserStore>();

        services.AddSingleton<ILookupNormalizer, TurkishLookupNormalizer>();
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
