namespace MediaManager.Application.Abstractions;

/// <summary>Yeni kullanıcı hesabı.</summary>
/// <param name="UserName">Giriş adı.</param>
/// <param name="DisplayName">Görünen ad.</param>
/// <param name="Password">Parola; yalnızca hash'i saklanır.</param>
/// <param name="Culture">Arayüz dili (ör. <c>tr-TR</c>).</param>
/// <param name="Role">Rol adı (<see cref="Users.AppRoles"/>).</param>
public sealed record NewUserAccount(string UserName, string DisplayName, string Password, string Culture, string Role);

/// <summary>Hesap oluşturma hatası; arayüz kendi dilinde gösterir (ADR-0031).</summary>
public enum AccountError
{
    /// <summary>Beklenmeyen hata; ayrıntı logda.</summary>
    Invalid,
    UserNameInvalid,
    UserNameTaken,
    DisplayNameInvalid,
    PasswordTooShort,

    /// <summary>Parola değişiminde mevcut parola hatalı.</summary>
    CurrentPasswordIncorrect,

    /// <summary>Yeni parola ve tekrarı eşleşmiyor.</summary>
    PasswordMismatch,
}

/// <summary>Hesap işleminin sonucu.</summary>
public sealed record AccountResult(Guid? UserId, IReadOnlyList<AccountError> Errors)
{
    public bool Succeeded => UserId is not null;
}

/// <summary>
/// Kullanıcı hesapları (Identity, ADR-0032). Application Identity tiplerini görmez; bu sözleşme Infrastructure'da
/// <c>UserManager</c> ile uygulanır.
/// </summary>
public interface IUserAccounts
{
    Task<bool> AnyAsync(CancellationToken cancellationToken);

    Task<AccountResult> CreateAsync(NewUserAccount account, CancellationToken cancellationToken);

    /// <summary>Roldeki en eski kullanıcı (ör. ilk SuperAdmin); yoksa <see langword="null"/>.</summary>
    Task<Guid?> FirstInRoleAsync(string role, CancellationToken cancellationToken);

    /// <summary>Erişim kontrolü için roller ve ebeveyn ayarları; kullanıcı yoksa veya pasifse <see langword="null"/>.</summary>
    Task<Security.AccessProfile?> GetAccessProfileAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Parolayı değiştirir (security stamp yenilenir, zorunlu değişiklik bayrağı kalkar); başarılıysa boş liste.</summary>
    Task<IReadOnlyList<AccountError>> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken);
}
