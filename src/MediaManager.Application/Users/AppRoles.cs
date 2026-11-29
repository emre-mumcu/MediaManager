namespace MediaManager.Application.Users;

/// <summary>
/// Kullanıcı rolleri (P0 §5, Architecture §5.5). Adlar tanımlayıcıdır, kullanıcıya gösterilmez; görünen adlar kaynak
/// dosyalarından gelir. Yetki tablosu Architecture §5.5'tedir.
/// </summary>
public static class AppRoles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string Admin = "Admin";
    public const string FamilyAdmin = "FamilyAdmin";
    public const string User = "User";
    public const string Child = "Child";

    /// <summary>Yetki sırasıyla, en geniş yetkiden en dara.</summary>
    public static readonly IReadOnlyList<string> All = [SuperAdmin, Admin, FamilyAdmin, User, Child];
}
