using System.Security.Claims;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;

namespace MediaManager.Infrastructure.Identity;

/// <summary>
/// Identity <see cref="SignInManager{TUser}"/> üzerinden parola denetimi ve kimlik çerezi (Architecture §5.1–5.2).
/// Hatalı denemeler kilitlemeye sayılır. Bilinmeyen kullanıcı adında da bir parola hash doğrulaması yapılır; yanıt süresi
/// kullanıcı adının var olup olmadığını belli etmez. Çerez, sunucu tarafı oturumun kimliğini taşır (ADR-0014).
/// </summary>
internal sealed class SignInService(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> users,
    IHttpContextAccessor httpContextAccessor,
    TimeProvider timeProvider) : ISignInService
{
    private static readonly ApplicationUser TimingDummy = new();
    private static readonly Lazy<string> DummyHash = new(() => new PasswordHasher<ApplicationUser>().HashPassword(TimingDummy, Guid.NewGuid().ToString("N")));

    public async Task<SignInAttempt> CheckPasswordAsync(string userName, string password, CancellationToken cancellationToken)
    {
        var user = await users.FindByNameAsync(userName);
        if (user is null)
        {
            users.PasswordHasher.VerifyHashedPassword(TimingDummy, DummyHash.Value, password);
            return new SignInAttempt(SignInOutcome.Failed, null, null);
        }

        var result = await signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        var outcome = result switch
        {
            // İkinci adım (TOTP) İB 5.6'da; o zamana kadar 2FA etkinleştirilemez.
            { Succeeded: true } when user.TwoFactorEnabled => SignInOutcome.RequiresTwoFactor,
            { Succeeded: true } => SignInOutcome.Succeeded,
            { IsLockedOut: true } => SignInOutcome.LockedOut,
            { IsNotAllowed: true } => SignInOutcome.NotAllowed,
            _ => SignInOutcome.Failed,
        };

        return new SignInAttempt(outcome, user.Id, user.PreferredCulture);
    }

    public async Task SignInAsync(Guid userId, Guid sessionId, bool remember)
    {
        var user = await RequireUserAsync(userId);
        user.LastLoginAt = timeProvider.GetUtcNow().UtcDateTime;
        await users.UpdateAsync(user);
        await signInManager.SignInWithClaimsAsync(user, new AuthenticationProperties { IsPersistent = remember }, [SessionClaim(sessionId)]);
    }

    public async Task RefreshAsync(Guid userId, Guid sessionId)
    {
        var user = await RequireUserAsync(userId);
        var current = await httpContextAccessor.HttpContext!.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        var properties = new AuthenticationProperties { IsPersistent = current.Properties?.IsPersistent ?? false };
        await signInManager.SignInWithClaimsAsync(user, properties, [SessionClaim(sessionId)]);
    }

    public Task SignOutAsync() => signInManager.SignOutAsync();

    private static Claim SessionClaim(Guid sessionId) => new(AppClaimTypes.SessionId, sessionId.ToString("N"));

    private async Task<ApplicationUser> RequireUserAsync(Guid userId) =>
        await users.FindByIdAsync(userId.ToString()) ?? throw new InvalidOperationException($"Kullanıcı bulunamadı: {userId}");
}
