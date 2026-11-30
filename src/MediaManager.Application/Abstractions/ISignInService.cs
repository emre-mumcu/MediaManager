namespace MediaManager.Application.Abstractions;

/// <summary>Parola ile giriş denemesinin sonucu.</summary>
public enum SignInOutcome
{
    Succeeded,

    /// <summary>Kullanıcı adı veya parola hatalı (hangisi olduğu söylenmez).</summary>
    Failed,

    /// <summary>Çok fazla hatalı deneme; hesap geçici olarak kilitli.</summary>
    LockedOut,

    /// <summary>Hesap pasif.</summary>
    NotAllowed,

    /// <summary>Parola doğru; ikinci adım (TOTP veya kurtarma kodu) gerekli. Bu tarayıcı güvenilir cihazsa istenmez.</summary>
    RequiresTwoFactor,
}

/// <summary>Parola denetiminin sonucu ve (biliniyorsa) kullanıcı.</summary>
public sealed record SignInAttempt(SignInOutcome Outcome, Guid? UserId, string? PreferredCulture);

/// <summary>Parolası doğrulanmış, ikinci adımı bekleyen giriş (kısa ömürlü çerezde; Architecture §5.3).</summary>
/// <param name="UserId">Kullanıcı.</param>
/// <param name="Remember">İlk adımda "Beni hatırla" seçildi mi.</param>
public sealed record PendingTwoFactor(Guid UserId, bool Remember);

/// <summary>
/// Kimlik çerezi işlemleri (Architecture §5.2). Parola denetimi ile çerezin verilmesi ayrıdır: arada sunucu tarafı oturum
/// oluşturulur ve kimliği çereze eklenir (ADR-0014). Çerez Web katmanında yapılandırılır; Application yalnızca bu
/// sözleşmeyi görür (ADR-0032).
/// </summary>
public interface ISignInService
{
    /// <summary>
    /// Parolayı denetler; hatalı deneme kilitlemeye sayılır. Çerez vermez. 2FA açıksa ve bu tarayıcı güvenilir cihaz
    /// değilse <see cref="SignInOutcome.RequiresTwoFactor"/> döner.
    /// </summary>
    Task<SignInAttempt> CheckPasswordAsync(string userName, string password, CancellationToken cancellationToken);

    /// <summary>İkinci adımı bekleyen girişi kısa ömürlü (5 dk) bir çereze yazar.</summary>
    Task BeginTwoFactorAsync(Guid userId, bool remember);

    Task<PendingTwoFactor?> GetPendingTwoFactorAsync();

    /// <summary>
    /// İkinci adım: authenticator kodu veya tek kullanımlık kurtarma kodu. Hatalı deneme kilitlemeye sayılır. Başarılıysa
    /// bekleyen giriş çerezi silinir ve istenirse bu tarayıcı 30 gün güvenilir cihaz olur.
    /// </summary>
    Task<SignInOutcome> VerifyTwoFactorAsync(Guid userId, string code, bool isRecoveryCode, bool rememberClient);

    /// <summary>
    /// Yeniden kimlik doğrulama (Architecture §5.4): parola ve 2FA açıksa authenticator kodu. Hatalı deneme kilitlemeye
    /// sayılır. Çerez vermez.
    /// </summary>
    Task<SignInOutcome> ReauthenticateAsync(Guid userId, string password, string? code);

    /// <summary>Oturum kimliğini ve kimlik doğrulama zamanını taşıyan kimlik çerezini verir.</summary>
    Task SignInAsync(Guid userId, Guid sessionId, bool remember);

    /// <summary>
    /// Çerezi güncel kullanıcı bilgisiyle yeniden verir (ör. parola değişiminden sonra); kalıcılık korunur. Kimlik doğrulama
    /// zamanı korunur; <paramref name="reauthenticated"/> ise şimdiye çekilir.
    /// </summary>
    Task RefreshAsync(Guid userId, Guid sessionId, bool reauthenticated = false);

    /// <summary>Bu tarayıcının güvenilir cihaz çerezini siler (diğer tarayıcılar security stamp ile en geç 1 dakikada düşer).</summary>
    Task ForgetTwoFactorClientAsync();

    Task SignOutAsync();
}
