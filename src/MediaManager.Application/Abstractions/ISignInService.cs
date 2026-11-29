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

    /// <summary>Parola doğru; ikinci adım (TOTP) gerekli (İB 5.6).</summary>
    RequiresTwoFactor,
}

/// <summary>Parola denetiminin sonucu ve (biliniyorsa) kullanıcı.</summary>
public sealed record SignInAttempt(SignInOutcome Outcome, Guid? UserId, string? PreferredCulture);

/// <summary>
/// Kimlik çerezi işlemleri (Architecture §5.2). Parola denetimi ile çerezin verilmesi ayrıdır: arada sunucu tarafı oturum
/// oluşturulur ve kimliği çereze eklenir (ADR-0014). Çerez Web katmanında yapılandırılır; Application yalnızca bu
/// sözleşmeyi görür (ADR-0032).
/// </summary>
public interface ISignInService
{
    /// <summary>Parolayı denetler; hatalı deneme kilitlemeye sayılır. Çerez vermez.</summary>
    Task<SignInAttempt> CheckPasswordAsync(string userName, string password, CancellationToken cancellationToken);

    /// <summary>Oturum kimliğini taşıyan kimlik çerezini verir.</summary>
    Task SignInAsync(Guid userId, Guid sessionId, bool remember);

    /// <summary>Çerezi güncel kullanıcı bilgisiyle yeniden verir (ör. parola değişiminden sonra); kalıcılık korunur.</summary>
    Task RefreshAsync(Guid userId, Guid sessionId);

    Task SignOutAsync();
}
