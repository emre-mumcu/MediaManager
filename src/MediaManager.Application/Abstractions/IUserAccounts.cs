namespace MediaManager.Application.Abstractions;

/// <summary>Yeni kullanıcı hesabı.</summary>
/// <param name="UserName">Giriş adı.</param>
/// <param name="DisplayName">Görünen ad.</param>
/// <param name="Password">Parola; yalnızca hash'i saklanır.</param>
/// <param name="Culture">Arayüz dili (ör. <c>tr-TR</c>).</param>
/// <param name="Role">Rol adı (<see cref="Users.AppRoles"/>).</param>
public sealed record NewUserAccount(string UserName, string DisplayName, string Password, string Culture, string Role)
{
    /// <summary>FamilyAdmin'e bağlı hesap (Architecture §5.5).</summary>
    public Guid? ManagedByUserId { get; init; }

    /// <summary>Ebeveyn kontrolü: izin verilen en yüksek yaş sınırı; <see langword="null"/> sınırsız.</summary>
    public int? MaxContentRatingAge { get; init; }

    public bool HideUnratedContent { get; init; }

    /// <summary>Geçici parola: ilk girişte değiştirilmesi zorunludur.</summary>
    public bool MustChangePassword { get; init; }
}

/// <summary>Yönetim ekranındaki hesap bilgisi. Her kullanıcının tek bir rolü vardır.</summary>
public sealed record UserAccountInfo(
    Guid Id,
    string UserName,
    string DisplayName,
    string Role,
    bool IsActive,
    Guid? ManagedByUserId,
    int? MaxContentRatingAge,
    bool HideUnratedContent,
    DateTime CreatedAt,
    DateTime? LastLoginAt,
    bool TwoFactorEnabled = false,
    bool CanTranscode = true,
    int? MaxStreamingBitrate = null);

/// <summary>
/// Yöneticinin değiştirebildiği hesap alanları. <c>CanTranscode</c> ve <c>MaxStreamingBitrate</c> (kbps; <see langword="null"/> sınırsız)
/// akış ayarlarıdır (İB 7.5).
/// </summary>
public sealed record UserAccountUpdate(
    string DisplayName,
    string Role,
    bool IsActive,
    Guid? ManagedByUserId,
    int? MaxContentRatingAge,
    bool HideUnratedContent,
    bool CanTranscode = true,
    int? MaxStreamingBitrate = null);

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

    /// <summary>İşlem bu kullanıcıya açık değil (Architecture §5.5 yetki tablosu).</summary>
    Forbidden,

    /// <summary>Hesap bulunamadı veya görülemez.</summary>
    NotFound,

    /// <summary>Bu rol atanamaz.</summary>
    RoleNotAllowed,

    /// <summary>Davet kodu geçersiz, kullanılmış veya süresi dolmuş (ayrım yapılmaz).</summary>
    InvitationInvalid,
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

    Task<IReadOnlyList<UserAccountInfo>> ListAsync(CancellationToken cancellationToken);

    Task<UserAccountInfo?> FindAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Kullanıcı adıyla (Türkçe katlamalı normalleştirme, ADR-0032) arar.</summary>
    Task<UserAccountInfo?> FindByUserNameAsync(string userName, CancellationToken cancellationToken);

    /// <summary>
    /// Hesabı günceller. Rol değişirse veya hesap pasifleşirse security stamp yenilenir (çerezler en geç 1 dakikada düşer).
    /// </summary>
    Task<IReadOnlyList<AccountError>> UpdateAsync(Guid userId, UserAccountUpdate update, CancellationToken cancellationToken);

    /// <summary>
    /// Geçici parola atar: ilk girişte değiştirme zorunlu olur, kilit kaldırılır, security stamp yenilenir.
    /// </summary>
    Task<IReadOnlyList<AccountError>> SetTemporaryPasswordAsync(Guid userId, string password, CancellationToken cancellationToken);

    /// <summary>Hesabı siler (davetle kayıt tamamlanamazsa geri alma için).</summary>
    Task DeleteAsync(Guid userId, CancellationToken cancellationToken);
}
