using MediaManager.Application.Abstractions;

namespace MediaManager.Application.Users;

/// <summary>
/// Kullanıcı yönetimi yetki tablosu (Architecture §5.5, karar K2). Saf kurallardır; servisler ve sayfalar buradan sorar.
/// <list type="bullet">
/// <item>SuperAdmin herkesi yönetir ve her rolü atar.</item>
/// <item>Admin SuperAdmin dışındakileri yönetir; Admin ve altındaki rolleri atar.</item>
/// <item>FamilyAdmin yalnızca kendine bağlı User ve Child hesaplarını görür ve yönetir; yalnızca bu iki rolü atar.</item>
/// <item>Kimse kendi hesabını yönetim ekranından değiştiremez (kendini kilitleme veya yetki yükseltme yok).</item>
/// </list>
/// </summary>
public static class UserManagementPolicy
{
    private static readonly string[] AdminAssignable = [AppRoles.Admin, AppRoles.FamilyAdmin, AppRoles.User, AppRoles.Child];
    private static readonly string[] FamilyAssignable = [AppRoles.User, AppRoles.Child];

    public static bool IsAdministrator(string role) => role is AppRoles.SuperAdmin or AppRoles.Admin;

    /// <summary>Kullanıcı yönetimi ekranlarını kullanabilir mi.</summary>
    public static bool CanManageUsers(string role) => IsAdministrator(role) || role == AppRoles.FamilyAdmin;

    /// <summary>Kütüphane erişimi ve ebeveyn kontrolü yalnızca bu rollerde anlamlıdır (yöneticiler her şeyi görür).</summary>
    public static bool HasRestrictedAccess(string role) => !IsAdministrator(role);

    /// <summary>Bir FamilyAdmin'e bağlanabilecek roller.</summary>
    public static bool IsFamilyMemberRole(string role) => role is AppRoles.User or AppRoles.Child;

    public static IReadOnlyList<string> AssignableRoles(string actorRole) => actorRole switch
    {
        AppRoles.SuperAdmin => AppRoles.All,
        AppRoles.Admin => AdminAssignable,
        AppRoles.FamilyAdmin => FamilyAssignable,
        _ => [],
    };

    /// <summary>Hesap bağlantısını (yöneten FamilyAdmin) yalnızca yöneticiler değiştirir.</summary>
    public static bool CanAssignManager(string actorRole) => IsAdministrator(actorRole);

    /// <summary>Listede görebilir mi (Admin, SuperAdmin hesaplarını görür ama yönetemez).</summary>
    public static bool CanSee(Guid actorId, string actorRole, UserAccountInfo target) => actorRole switch
    {
        AppRoles.SuperAdmin or AppRoles.Admin => true,
        AppRoles.FamilyAdmin => target.ManagedByUserId == actorId,
        _ => false,
    };

    /// <summary>Düzenleyebilir, pasifleştirebilir, parolasını sıfırlayabilir mi.</summary>
    public static bool CanManage(Guid actorId, string actorRole, UserAccountInfo target) =>
        target.Id != actorId && actorRole switch
        {
            AppRoles.SuperAdmin => true,
            AppRoles.Admin => target.Role != AppRoles.SuperAdmin,
            AppRoles.FamilyAdmin => target.ManagedByUserId == actorId && IsFamilyMemberRole(target.Role),
            _ => false,
        };
}
