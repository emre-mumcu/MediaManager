using MediaManager.Application.Abstractions;
using Microsoft.AspNetCore.Identity;

namespace MediaManager.Infrastructure.Identity;

/// <summary>
/// Identity <see cref="SignInManager{TUser}"/> üzerinden parola ile giriş (Architecture §5.1–5.2). Hatalı denemeler
/// kilitlemeye sayılır. Bilinmeyen kullanıcı adında da bir parola hash doğrulaması yapılır; yanıt süresi kullanıcı adının
/// var olup olmadığını belli etmez.
/// </summary>
internal sealed class SignInService(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> users,
    TimeProvider timeProvider) : ISignInService
{
    private static readonly ApplicationUser TimingDummy = new();
    private static readonly Lazy<string> DummyHash = new(() => new PasswordHasher<ApplicationUser>().HashPassword(TimingDummy, Guid.NewGuid().ToString("N")));

    public async Task<SignInAttempt> PasswordSignInAsync(string userName, string password, bool remember, CancellationToken cancellationToken)
    {
        var user = await users.FindByNameAsync(userName);
        if (user is null)
        {
            users.PasswordHasher.VerifyHashedPassword(TimingDummy, DummyHash.Value, password);
            return new SignInAttempt(SignInOutcome.Failed, null, null);
        }

        var result = await signInManager.PasswordSignInAsync(user, password, remember, lockoutOnFailure: true);
        var outcome = result switch
        {
            { Succeeded: true } => SignInOutcome.Succeeded,
            { IsLockedOut: true } => SignInOutcome.LockedOut,
            { IsNotAllowed: true } => SignInOutcome.NotAllowed,
            { RequiresTwoFactor: true } => SignInOutcome.RequiresTwoFactor,
            _ => SignInOutcome.Failed,
        };

        if (outcome == SignInOutcome.Succeeded)
        {
            user.LastLoginAt = timeProvider.GetUtcNow().UtcDateTime;
            await users.UpdateAsync(user);
        }

        return new SignInAttempt(outcome, user.Id, user.PreferredCulture);
    }

    public Task SignOutAsync() => signInManager.SignOutAsync();
}
