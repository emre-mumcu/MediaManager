using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Domain.Operations;

namespace MediaManager.Application.Accounts;

/// <summary>2FA kurulum bilgisi: elle girilecek anahtar (4'lü gruplar) ve QR kodu (SVG).</summary>
public sealed record TwoFactorSetup(string ManualKey, string QrSvg);

/// <summary>
/// Kullanıcının kendi 2FA işlemleri (P0 §5, Architecture §5.3). Sayfa yeniden kimlik doğrulama ister (§5.4).
/// <list type="bullet">
/// <item>Kurulum: anahtar → QR ve elle anahtar → kod doğrulama → etkinleştirme → 10 kurtarma kodu (yalnızca bir kez gösterilir).</item>
/// <item>Etkinleştirme, kapatma ve güvenilir cihazları unutma security stamp'i yeniler: diğer oturumlar kapatılır, bu oturumun
/// çerezi yeniden verilir.</item>
/// <item>Güvenilir cihaz çerezi bu tarayıcıda hemen silinir; diğer tarayıcılarda security stamp denetimiyle en geç 1 dakikada
/// geçersiz olur.</item>
/// </list>
/// </summary>
public sealed class TwoFactorService(
    IMediaDbContext db,
    ITwoFactorAccounts twoFactor,
    IQrCodes qrCodes,
    ISignInService signIn,
    SessionService sessions,
    TimeProvider timeProvider)
{
    public const int RecoveryCodeCount = 10;
    private const int KeyGroupLength = 4;

    public Task<TwoFactorStatus> GetStatusAsync(Guid userId, CancellationToken cancellationToken) =>
        twoFactor.GetStatusAsync(userId, cancellationToken);

    /// <summary>
    /// Kurulum bilgisi. <paramref name="issuer"/> authenticator uygulamasında görünen addır (yapılandırmadaki ürün adı).
    /// </summary>
    public async Task<TwoFactorSetup> BeginSetupAsync(Guid userId, string userName, string issuer, CancellationToken cancellationToken)
    {
        var key = await twoFactor.GetOrCreateSetupKeyAsync(userId, cancellationToken);
        var uri = OtpAuthUri(issuer, userName, key);
        return new TwoFactorSetup(FormatKey(key), qrCodes.ToSvg(uri));
    }

    /// <summary>Kodu doğrular ve 2FA'yı etkinleştirir; kod hatalıysa <see langword="null"/>, doğruysa kurtarma kodları.</summary>
    public async Task<IReadOnlyList<string>?> EnableAsync(Guid userId, Guid sessionId, string code, string? ipAddress, CancellationToken cancellationToken)
    {
        if (!await twoFactor.EnableAsync(userId, code, cancellationToken))
        {
            return null;
        }

        var codes = await twoFactor.GenerateRecoveryCodesAsync(userId, RecoveryCodeCount, cancellationToken);
        await AfterStampChangeAsync(userId, sessionId, AuditActions.TwoFactorEnabled, ipAddress, cancellationToken);
        return codes;
    }

    public async Task<IReadOnlyList<string>> RegenerateRecoveryCodesAsync(Guid userId, string? ipAddress, CancellationToken cancellationToken)
    {
        var codes = await twoFactor.GenerateRecoveryCodesAsync(userId, RecoveryCodeCount, cancellationToken);
        db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.RecoveryCodesRegenerated, timeProvider.GetUtcNow().UtcDateTime, userId, ipAddress: ipAddress));
        await db.SaveChangesAsync(cancellationToken);
        return codes;
    }

    public async Task DisableAsync(Guid userId, Guid sessionId, string? ipAddress, CancellationToken cancellationToken)
    {
        await twoFactor.DisableAsync(userId, cancellationToken);
        await signIn.ForgetTwoFactorClientAsync();
        await AfterStampChangeAsync(userId, sessionId, AuditActions.TwoFactorDisabled, ipAddress, cancellationToken);
    }

    public async Task ForgetTrustedDevicesAsync(Guid userId, Guid sessionId, string? ipAddress, CancellationToken cancellationToken)
    {
        await twoFactor.ForgetTrustedDevicesAsync(userId, cancellationToken);
        await signIn.ForgetTwoFactorClientAsync();
        await AfterStampChangeAsync(userId, sessionId, AuditActions.TrustedDevicesForgotten, ipAddress, cancellationToken);
    }

    /// <summary><c>otpauth://totp/Issuer:kullanıcı?secret=...&amp;issuer=Issuer&amp;digits=6&amp;period=30</c> (Google Authenticator biçimi).</summary>
    internal static string OtpAuthUri(string issuer, string userName, string key)
    {
        var label = Uri.EscapeDataString(issuer) + ":" + Uri.EscapeDataString(userName);
        return $"otpauth://totp/{label}?secret={key}&issuer={Uri.EscapeDataString(issuer)}&digits=6&period=30";
    }

    /// <summary>Elle yazmayı kolaylaştırmak için küçük harf ve 4'lü gruplar (authenticator uygulamaları boşlukları yok sayar).</summary>
    internal static string FormatKey(string key) =>
        string.Join(' ', key.ToLowerInvariant().Chunk(KeyGroupLength).Select(chunk => new string(chunk)));

    private async Task AfterStampChangeAsync(Guid userId, Guid sessionId, string action, string? ipAddress, CancellationToken cancellationToken)
    {
        await sessions.RevokeOthersAsync(userId, sessionId, ipAddress, cancellationToken);
        await signIn.RefreshAsync(userId, sessionId);
        db.AuditLog.Add(AuditEntry.Create(AuditActor.User, action, timeProvider.GetUtcNow().UtcDateTime, userId, ipAddress: ipAddress));
        await db.SaveChangesAsync(cancellationToken);
    }
}
