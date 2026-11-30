using MediaManager.Application.Abstractions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace MediaManager.Infrastructure.Identity;

/// <summary>
/// TOTP 2FA (Architecture §5.3). Anahtar <see cref="ProtectedUserStore"/> ile şifreli, kurtarma kodları hash'li saklanır.
/// Anahtar, kod ve kurtarma kodları loglanmaz (CLAUDE.md §5).
/// </summary>
internal sealed class TwoFactorAccounts(UserManager<ApplicationUser> users, ILogger<TwoFactorAccounts> logger) : ITwoFactorAccounts
{
    public async Task<TwoFactorStatus> GetStatusAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await RequireAsync(userId);
        return new TwoFactorStatus(user.TwoFactorEnabled, user.TwoFactorEnabled ? await users.CountRecoveryCodesAsync(user) : 0);
    }

    public async Task<string> GetOrCreateSetupKeyAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await RequireAsync(userId);
        var key = await users.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await users.ResetAuthenticatorKeyAsync(user);
            key = await users.GetAuthenticatorKeyAsync(user);
        }

        return key ?? throw new InvalidOperationException("Authenticator anahtarı üretilemedi.");
    }

    public async Task<bool> EnableAsync(Guid userId, string code, CancellationToken cancellationToken)
    {
        var user = await RequireAsync(userId);
        var normalized = new string(code.Where(char.IsAsciiDigit).ToArray());
        if (!await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, normalized))
        {
            return false;
        }

        await users.SetTwoFactorEnabledAsync(user, true);
        await users.UpdateSecurityStampAsync(user);
        logger.LogInformation("2FA etkinleştirildi: {UserId}", userId);
        return true;
    }

    public async Task<IReadOnlyList<string>> GenerateRecoveryCodesAsync(Guid userId, int count, CancellationToken cancellationToken)
    {
        var user = await RequireAsync(userId);
        return (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, count))?.ToList() ?? [];
    }

    public async Task DisableAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await RequireAsync(userId);
        await users.SetTwoFactorEnabledAsync(user, false);
        await users.RemoveAuthenticationTokenAsync(user, ProtectedUserStore.InternalLoginProvider, ProtectedUserStore.AuthenticatorKeyTokenName);
        await users.RemoveAuthenticationTokenAsync(user, ProtectedUserStore.InternalLoginProvider, ProtectedUserStore.RecoveryCodeTokenName);
        await users.UpdateSecurityStampAsync(user);
        logger.LogInformation("2FA kapatıldı: {UserId}", userId);
    }

    public async Task ForgetTrustedDevicesAsync(Guid userId, CancellationToken cancellationToken)
    {
        await users.UpdateSecurityStampAsync(await RequireAsync(userId));
        logger.LogInformation("Güvenilir cihazlar unutuldu: {UserId}", userId);
    }

    private async Task<ApplicationUser> RequireAsync(Guid userId) =>
        await users.FindByIdAsync(userId.ToString()) ?? throw new InvalidOperationException($"Kullanıcı bulunamadı: {userId}");
}
