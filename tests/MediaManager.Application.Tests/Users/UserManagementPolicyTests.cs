using MediaManager.Application.Abstractions;
using MediaManager.Application.Users;

namespace MediaManager.Application.Tests.Users;

/// <summary>
/// Kullanıcı yönetimi yetki tablosu (Architecture §5.5, karar K2; Phase 5 kabul kriteri 5). Sunucu ayarları, metadata,
/// izleme geçmişi ve transcoding satırları ilgili özelliklerle birlikte (Phase 6, 7, 10) test edilir.
/// </summary>
public sealed class UserManagementPolicyTests
{
    private static readonly Guid Actor = Guid.CreateVersion7();
    private static readonly Guid OtherFamilyAdmin = Guid.CreateVersion7();

    [Theory]
    [InlineData(AppRoles.SuperAdmin, true)]
    [InlineData(AppRoles.Admin, true)]
    [InlineData(AppRoles.FamilyAdmin, true)]
    [InlineData(AppRoles.User, false)]
    [InlineData(AppRoles.Child, false)]
    public void Only_administrators_and_family_administrators_manage_users(string role, bool expected) =>
        Assert.Equal(expected, UserManagementPolicy.CanManageUsers(role));

    [Theory]
    [InlineData(AppRoles.SuperAdmin, "SuperAdmin,Admin,FamilyAdmin,User,Child")]
    [InlineData(AppRoles.Admin, "Admin,FamilyAdmin,User,Child")]
    [InlineData(AppRoles.FamilyAdmin, "User,Child")]
    [InlineData(AppRoles.User, "")]
    [InlineData(AppRoles.Child, "")]
    public void Assignable_roles_follow_the_permission_table(string role, string expected) =>
        Assert.Equal(expected, string.Join(',', UserManagementPolicy.AssignableRoles(role)));

    [Theory]
    // Kullanıcı oluşturma, parola sıfırlama, kütüphane erişimi ve ebeveyn kontrolü satırları (aynı kural).
    [InlineData(AppRoles.SuperAdmin, AppRoles.SuperAdmin, null, true)]
    [InlineData(AppRoles.SuperAdmin, AppRoles.Admin, null, true)]
    [InlineData(AppRoles.Admin, AppRoles.SuperAdmin, null, false)] // "SuperAdmin hariç"
    [InlineData(AppRoles.Admin, AppRoles.Admin, null, true)]
    [InlineData(AppRoles.Admin, AppRoles.Child, null, true)]
    [InlineData(AppRoles.FamilyAdmin, AppRoles.User, "self", true)] // "yalnızca kendine bağlı"
    [InlineData(AppRoles.FamilyAdmin, AppRoles.Child, "self", true)]
    [InlineData(AppRoles.FamilyAdmin, AppRoles.Child, "other", false)]
    [InlineData(AppRoles.FamilyAdmin, AppRoles.Child, null, false)]
    [InlineData(AppRoles.FamilyAdmin, AppRoles.FamilyAdmin, "self", false)]
    [InlineData(AppRoles.User, AppRoles.Child, null, false)]
    [InlineData(AppRoles.Child, AppRoles.Child, null, false)]
    public void Management_scope_follows_the_permission_table(string actorRole, string targetRole, string? managedBy, bool expected)
    {
        var target = Target(targetRole, managedBy switch
        {
            "self" => Actor,
            "other" => OtherFamilyAdmin,
            _ => null,
        });

        Assert.Equal(expected, UserManagementPolicy.CanManage(Actor, actorRole, target));
    }

    [Theory]
    [InlineData(AppRoles.SuperAdmin)]
    [InlineData(AppRoles.Admin)]
    [InlineData(AppRoles.FamilyAdmin)]
    public void Nobody_manages_their_own_account_from_the_admin_screens(string role) =>
        Assert.False(UserManagementPolicy.CanManage(Actor, role, Target(role, null) with { Id = Actor }));

    [Fact]
    public void Admin_sees_super_administrators_but_family_admin_sees_only_linked_accounts()
    {
        Assert.True(UserManagementPolicy.CanSee(Actor, AppRoles.Admin, Target(AppRoles.SuperAdmin, null)));
        Assert.True(UserManagementPolicy.CanSee(Actor, AppRoles.FamilyAdmin, Target(AppRoles.Child, Actor)));
        Assert.False(UserManagementPolicy.CanSee(Actor, AppRoles.FamilyAdmin, Target(AppRoles.Child, OtherFamilyAdmin)));
        Assert.False(UserManagementPolicy.CanSee(Actor, AppRoles.User, Target(AppRoles.Child, null)));
    }

    [Fact]
    public void Only_administrators_link_accounts_to_a_family_administrator()
    {
        Assert.True(UserManagementPolicy.CanAssignManager(AppRoles.Admin));
        Assert.False(UserManagementPolicy.CanAssignManager(AppRoles.FamilyAdmin));
    }

    private static UserAccountInfo Target(string role, Guid? managedBy) =>
        new(Guid.CreateVersion7(), "hedef", "Hedef", role, true, managedBy, null, false, DateTime.UtcNow, null);
}
