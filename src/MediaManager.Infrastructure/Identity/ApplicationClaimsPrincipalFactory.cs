using System.Security.Claims;
using MediaManager.Application.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.Identity;

/// <summary>Kimlik çerezine görünen adı, zorunlu parola değişikliği ve 2FA durumunu ekler; roller Identity tarafından eklenir.</summary>
internal sealed class ApplicationClaimsPrincipalFactory(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole<Guid>>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(AppClaimTypes.DisplayName, user.DisplayName));
        if (user.MustChangePassword)
        {
            identity.AddClaim(new Claim(AppClaimTypes.MustChangePassword, "true"));
        }

        if (user.TwoFactorEnabled)
        {
            identity.AddClaim(new Claim(AppClaimTypes.TwoFactorEnabled, "true"));
        }

        return identity;
    }
}
