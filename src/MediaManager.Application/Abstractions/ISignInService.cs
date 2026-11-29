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

/// <summary>Giriş denemesi: sonuç ve (biliniyorsa) kullanıcı.</summary>
public sealed record SignInAttempt(SignInOutcome Outcome, Guid? UserId, string? PreferredCulture);

/// <summary>
/// Oturum açma ve kapatma (Architecture §5.2). Kimlik çerezi Web katmanında yapılandırılır; Application yalnızca bu
/// sözleşmeyi görür (ADR-0032).
/// </summary>
public interface ISignInService
{
    Task<SignInAttempt> PasswordSignInAsync(string userName, string password, bool remember, CancellationToken cancellationToken);

    Task SignOutAsync();
}
