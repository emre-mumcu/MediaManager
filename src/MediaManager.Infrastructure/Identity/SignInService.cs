using System.Globalization;
using System.Security.Claims;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;

namespace MediaManager.Infrastructure.Identity;

/// <summary>
/// Identity <see cref="SignInManager{TUser}"/> üzerinden parola denetimi, 2FA ikinci adımı ve kimlik çerezi
/// (Architecture §5.1–5.4).
/// <list type="bullet">
/// <item>Hatalı parola ve hatalı 2FA kodu kilitlemeye sayılır (5 deneme → 15 dk).</item>
/// <item>Bilinmeyen kullanıcı adında da bir parola hash doğrulaması yapılır; yanıt süresi kullanıcı adının var olup olmadığını
/// belli etmez.</item>
/// <item>İkinci adımı bekleyen giriş Identity'nin kısa ömürlü <c>TwoFactorUserId</c> çerezinde, güvenilir cihaz
/// <c>TwoFactorRememberMe</c> çerezinde (security stamp'e bağlı) tutulur.</item>
/// <item>Kimlik çerezi sunucu tarafı oturumun kimliğini (ADR-0014) ve kimlik doğrulama zamanını taşır.</item>
/// </list>
/// </summary>
internal sealed class SignInService(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> users,
    IHttpContextAccessor httpContextAccessor,
    TimeProvider timeProvider) : ISignInService
{
    private const string RememberClaimType = "mm:remember";

    private static readonly ApplicationUser TimingDummy = new();
    private static readonly Lazy<string> DummyHash = new(() => new PasswordHasher<ApplicationUser>().HashPassword(TimingDummy, Guid.NewGuid().ToString("N")));

    private HttpContext Http => httpContextAccessor.HttpContext ?? throw new InvalidOperationException("HTTP isteği dışında oturum işlemi yapılamaz.");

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
            { Succeeded: true } when user.TwoFactorEnabled && !await signInManager.IsTwoFactorClientRememberedAsync(user) => SignInOutcome.RequiresTwoFactor,
            { Succeeded: true } => SignInOutcome.Succeeded,
            { IsLockedOut: true } => SignInOutcome.LockedOut,
            { IsNotAllowed: true } => SignInOutcome.NotAllowed,
            _ => SignInOutcome.Failed,
        };

        return new SignInAttempt(outcome, user.Id, user.PreferredCulture);
    }

    public Task BeginTwoFactorAsync(Guid userId, bool remember)
    {
        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Name, userId.ToString()),
                new Claim(RememberClaimType, remember ? "true" : "false"),
            ],
            IdentityConstants.TwoFactorUserIdScheme);
        return Http.SignInAsync(IdentityConstants.TwoFactorUserIdScheme, new ClaimsPrincipal(identity));
    }

    public async Task<PendingTwoFactor?> GetPendingTwoFactorAsync()
    {
        var result = await Http.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme);
        return result.Succeeded && Guid.TryParse(result.Principal.FindFirstValue(ClaimTypes.Name), out var userId)
            ? new PendingTwoFactor(userId, result.Principal.FindFirstValue(RememberClaimType) == "true")
            : null;
    }

    public async Task<SignInOutcome> VerifyTwoFactorAsync(Guid userId, string code, bool isRecoveryCode, bool rememberClient)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || !await signInManager.CanSignInAsync(user))
        {
            return SignInOutcome.NotAllowed;
        }

        var outcome = await VerifyCodeAsync(user, code, isRecoveryCode);
        if (outcome != SignInOutcome.Succeeded)
        {
            return outcome;
        }

        await Http.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        if (rememberClient)
        {
            await signInManager.RememberTwoFactorClientAsync(user);
        }

        return SignInOutcome.Succeeded;
    }

    public async Task<SignInOutcome> ReauthenticateAsync(Guid userId, string password, string? code)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return SignInOutcome.NotAllowed;
        }

        var result = await signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (!result.Succeeded)
        {
            return result.IsLockedOut ? SignInOutcome.LockedOut : result.IsNotAllowed ? SignInOutcome.NotAllowed : SignInOutcome.Failed;
        }

        return user.TwoFactorEnabled ? await VerifyCodeAsync(user, code ?? string.Empty, isRecoveryCode: false) : SignInOutcome.Succeeded;
    }

    public async Task SignInAsync(Guid userId, Guid sessionId, bool remember)
    {
        var user = await RequireUserAsync(userId);
        user.LastLoginAt = timeProvider.GetUtcNow().UtcDateTime;
        await users.UpdateAsync(user);
        await signInManager.SignInWithClaimsAsync(
            user, new AuthenticationProperties { IsPersistent = remember }, [SessionClaim(sessionId), AuthenticatedAtClaim(timeProvider.GetUtcNow())]);
    }

    public async Task RefreshAsync(Guid userId, Guid sessionId, bool reauthenticated = false)
    {
        var user = await RequireUserAsync(userId);
        var current = await Http.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        var authenticatedAt = !reauthenticated && current.Principal?.FindFirst(AppClaimTypes.AuthenticatedAt) is { } existing
            ? existing
            : AuthenticatedAtClaim(timeProvider.GetUtcNow());
        var properties = new AuthenticationProperties { IsPersistent = current.Properties?.IsPersistent ?? false };
        await signInManager.SignInWithClaimsAsync(user, properties, [SessionClaim(sessionId), new Claim(authenticatedAt.Type, authenticatedAt.Value)]);
    }

    public Task SignOutAsync() => signInManager.SignOutAsync();

    public Task ForgetTwoFactorClientAsync() => signInManager.ForgetTwoFactorClientAsync();

    /// <summary>Kod doğrulaması; hatalı deneme kilitlemeye sayılır, doğru deneme sayacı sıfırlar.</summary>
    private async Task<SignInOutcome> VerifyCodeAsync(ApplicationUser user, string code, bool isRecoveryCode)
    {
        if (await users.IsLockedOutAsync(user))
        {
            return SignInOutcome.LockedOut;
        }

        var normalized = new string(code.Where(c => !char.IsWhiteSpace(c)).ToArray());
        var valid = isRecoveryCode
            ? (await users.RedeemTwoFactorRecoveryCodeAsync(user, normalized)).Succeeded
            : await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, normalized.Replace("-", string.Empty, StringComparison.Ordinal));
        if (valid)
        {
            await users.ResetAccessFailedCountAsync(user);
            return SignInOutcome.Succeeded;
        }

        await users.AccessFailedAsync(user);
        return await users.IsLockedOutAsync(user) ? SignInOutcome.LockedOut : SignInOutcome.Failed;
    }

    private static Claim SessionClaim(Guid sessionId) => new(AppClaimTypes.SessionId, sessionId.ToString("N"));

    private static Claim AuthenticatedAtClaim(DateTimeOffset now) =>
        new(AppClaimTypes.AuthenticatedAt, now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), ClaimValueTypes.Integer64);

    private async Task<ApplicationUser> RequireUserAsync(Guid userId) =>
        await users.FindByIdAsync(userId.ToString()) ?? throw new InvalidOperationException($"Kullanıcı bulunamadı: {userId}");
}
