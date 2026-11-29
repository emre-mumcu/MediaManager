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
}
