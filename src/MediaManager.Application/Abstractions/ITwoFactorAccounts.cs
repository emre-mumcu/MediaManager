namespace MediaManager.Application.Abstractions;

/// <summary>Kullanıcının 2FA durumu.</summary>
/// <param name="Enabled">TOTP etkin mi.</param>
/// <param name="RecoveryCodesLeft">Kullanılmamış kurtarma kodu sayısı.</param>
public sealed record TwoFactorStatus(bool Enabled, int RecoveryCodesLeft);

/// <summary>
/// TOTP 2FA işlemleri (Architecture §5.3, ADR-0013). Identity ile uygulanır; authenticator anahtarı şifreli, kurtarma
/// kodları hash'li saklanır (<c>ProtectedUserStore</c>). Anahtar ve kodlar hiçbir koşulda loglanmaz.
/// </summary>
public interface ITwoFactorAccounts
{
    Task<TwoFactorStatus> GetStatusAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Kurulum için anahtar: varsa mevcut (henüz etkinleştirilmemiş) anahtar, yoksa yenisi. Base32.</summary>
    Task<string> GetOrCreateSetupKeyAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Authenticator kodunu doğrular; doğruysa 2FA'yı etkinleştirir ve security stamp'i yeniler.</summary>
    Task<bool> EnableAsync(Guid userId, string code, CancellationToken cancellationToken);

    /// <summary>Yeni kurtarma kodları üretir (eskiler geçersiz olur). Kodlar yalnızca bu dönüşte düz metindir.</summary>
    Task<IReadOnlyList<string>> GenerateRecoveryCodesAsync(Guid userId, int count, CancellationToken cancellationToken);

    /// <summary>
    /// 2FA'yı kapatır: anahtar ve kurtarma kodları silinir, security stamp yenilenir (güvenilir cihazlar da unutulur).
    /// Kullanıcının kendi işlemi, yönetici sıfırlaması ve <c>reset-admin</c> aynı yolu kullanır.
    /// </summary>
    Task DisableAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Security stamp'i yeniler: bütün güvenilir cihaz çerezleri (ve diğer oturum çerezleri) geçersiz olur.</summary>
    Task ForgetTrustedDevicesAsync(Guid userId, CancellationToken cancellationToken);
}
