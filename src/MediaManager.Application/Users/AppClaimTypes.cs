namespace MediaManager.Application.Users;

/// <summary>Kimlik çerezine eklenen uygulamaya özgü claim türleri.</summary>
public static class AppClaimTypes
{
    /// <summary>Kullanıcının görünen adı (kabuktaki kullanıcı menüsü).</summary>
    public const string DisplayName = "mm:display_name";

    /// <summary>Sunucu tarafı oturumun kimliği (ADR-0014); her istekte doğrulanır.</summary>
    public const string SessionId = "mm:sid";

    /// <summary>Varsa kullanıcı önce parolasını değiştirmek zorundadır (geçici parola sonrası).</summary>
    public const string MustChangePassword = "mm:must_change_password";

    /// <summary>Son kimlik doğrulama zamanı (Unix saniye); hassas işlemlerde yeniden kimlik doğrulama için (Architecture §5.4).</summary>
    public const string AuthenticatedAt = "mm:auth_time";

    /// <summary>Varsa kullanıcının 2FA'sı etkindir (yöneticiler için zorunlu 2FA kuralı).</summary>
    public const string TwoFactorEnabled = "mm:2fa";
}
