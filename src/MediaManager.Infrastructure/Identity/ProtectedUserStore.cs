using System.Security.Cryptography;
using System.Text;
using MediaManager.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Infrastructure.Identity;

/// <summary>
/// 2FA sırlarını düz metin saklamayan kullanıcı deposu (ADR-0013, CLAUDE.md §5). Identity'nin varsayılan
/// <c>UserStore</c>'u <c>AspNetUserTokens</c> tablosuna authenticator anahtarını ve recovery code'ları düz metin yazar:
/// <list type="bullet">
/// <item>Authenticator anahtarı Data Protection ile şifrelenir (amaç: <see cref="AuthenticatorKeyPurpose"/>).</item>
/// <item>Recovery code'lar SHA-256 ile hash'lenir; kod yalnızca üretildiği anda kullanıcıya gösterilir.</item>
/// </list>
/// </summary>
public sealed class ProtectedUserStore(
    MediaDbContext context,
    IDataProtectionProvider dataProtectionProvider,
    ILogger<ProtectedUserStore> logger,
    IdentityErrorDescriber? describer = null)
    : UserStore<ApplicationUser, IdentityRole<Guid>, MediaDbContext, Guid>(context, describer)
{
    internal const string AuthenticatorKeyPurpose = "MediaManager.Identity.AuthenticatorKey.v1";

    // Identity'nin UserStoreBase sabitleriyle aynı değerler (orada private); sütun içeriği uyumlu kalır.
    internal const string InternalLoginProvider = "[AspNetUserStore]";
    internal const string AuthenticatorKeyTokenName = "AuthenticatorKey";
    internal const string RecoveryCodeTokenName = "RecoveryCodes";
    private const char RecoveryCodeSeparator = ';';

    private readonly IDataProtector _protector = dataProtectionProvider.CreateProtector(AuthenticatorKeyPurpose);

    public override Task SetAuthenticatorKeyAsync(ApplicationUser user, string key, CancellationToken cancellationToken) =>
        SetTokenAsync(user, InternalLoginProvider, AuthenticatorKeyTokenName, _protector.Protect(key), cancellationToken);

    public override async Task<string?> GetAuthenticatorKeyAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        var stored = await GetTokenAsync(user, InternalLoginProvider, AuthenticatorKeyTokenName, cancellationToken);
        if (stored is null)
        {
            return null;
        }

        try
        {
            return _protector.Unprotect(stored);
        }
        catch (CryptographicException exception)
        {
            // Anahtar halkası kaybolduysa 2FA doğrulanamaz; kurtarma yolu recovery code veya reset-admin'dir.
            logger.LogError(exception, "Authenticator anahtarı çözülemedi: {UserId}", user.Id);
            return null;
        }
    }

    public override Task ReplaceCodesAsync(ApplicationUser user, IEnumerable<string> recoveryCodes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recoveryCodes);
        var hashes = string.Join(RecoveryCodeSeparator, recoveryCodes.Select(HashRecoveryCode));
        return SetTokenAsync(user, InternalLoginProvider, RecoveryCodeTokenName, hashes, cancellationToken);
    }

    public override async Task<bool> RedeemCodeAsync(ApplicationUser user, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        var hashes = await StoredHashesAsync(user, cancellationToken);
        var candidate = Convert.FromHexString(HashRecoveryCode(code));

        var match = hashes.FindIndex(hash => CryptographicOperations.FixedTimeEquals(Convert.FromHexString(hash), candidate));
        if (match < 0)
        {
            return false;
        }

        hashes.RemoveAt(match);
        await SetTokenAsync(user, InternalLoginProvider, RecoveryCodeTokenName, string.Join(RecoveryCodeSeparator, hashes), cancellationToken);
        return true;
    }

    public override async Task<int> CountCodesAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        (await StoredHashesAsync(user, cancellationToken)).Count;

    /// <summary>
    /// Kodlar yüksek entropili rastgele değerler olduğu için tuzsuz SHA-256 yeterlidir (ADR-0013). Kullanıcının
    /// yazımındaki boşluk ve küçük harf farkı yok sayılır.
    /// </summary>
    internal static string HashRecoveryCode(string code)
    {
        var normalized = new string(code.Where(c => !char.IsWhiteSpace(c)).Select(char.ToUpperInvariant).ToArray());
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }

    private async Task<List<string>> StoredHashesAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        var stored = await GetTokenAsync(user, InternalLoginProvider, RecoveryCodeTokenName, cancellationToken);
        return string.IsNullOrEmpty(stored)
            ? []
            : stored.Split(RecoveryCodeSeparator, StringSplitOptions.RemoveEmptyEntries).ToList();
    }
}
