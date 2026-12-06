using System.Text.Json;
using System.Globalization;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Accounts;
using MediaManager.Application.Audit;
using MediaManager.Application.Security;
using MediaManager.Domain.Accounts;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace MediaManager.Application.Users;

/// <summary>Yönetim işlemini yapan kullanıcı.</summary>
internal sealed record UserActor(Guid Id, string Role);

/// <summary>
/// Kullanıcı listesi satırı. <c>ManagerName</c>: bağlı olduğu FamilyAdmin'in görünen adı; <c>CanManage</c>: geçerli kullanıcı
/// bu hesabı düzenleyebilir mi.
/// </summary>
public sealed record UserListItem(
    Guid Id,
    string UserName,
    string DisplayName,
    string Role,
    bool IsActive,
    DateTime? LastLoginAt,
    string? ManagerName,
    bool CanManage,
    bool TwoFactorEnabled);

public sealed record NamedOption(Guid Id, string Name);

/// <summary>
/// Oluşturma ve düzenleme formlarının seçenekleri; yalnızca geçerli kullanıcının atayabildikleri. <c>Managers</c>:
/// bağlanabilecek FamilyAdmin'ler (bağlantıyı değiştiremeyen kullanıcı için boş); <c>RatingAges</c>: yaş sınırı seçenekleri.
/// </summary>
public sealed record UserFormOptions(
    IReadOnlyList<string> Roles,
    IReadOnlyList<NamedOption> Libraries,
    IReadOnlyList<NamedOption> Managers,
    IReadOnlyList<int> RatingAges);

/// <summary>Düzenleme ekranı: hesap, mevcut kütüphane erişimleri ve seçenekler.</summary>
public sealed record UserEditor(UserAccountInfo User, IReadOnlyList<Guid> LibraryIds, UserFormOptions Options);

/// <summary>Yeni hesap. Parola sistem tarafından üretilir (kullanıcı kararı, 2026-11-30).</summary>
public sealed record CreateUserRequest(
    string UserName,
    string DisplayName,
    string Role,
    IReadOnlyList<Guid> LibraryIds,
    int? MaxContentRatingAge,
    bool HideUnratedContent,
    Guid? ManagedByUserId);

/// <summary>Hesap güncellemesi; akış ayarları (İB 7.5): dönüştürme izni ve bit hızı sınırı (kbps, <see langword="null"/> sınırsız).</summary>
public sealed record UpdateUserRequest(
    string DisplayName,
    string Role,
    bool IsActive,
    IReadOnlyList<Guid> LibraryIds,
    int? MaxContentRatingAge,
    bool HideUnratedContent,
    Guid? ManagedByUserId,
    bool CanTranscode = true,
    int? MaxStreamingBitrate = null);

/// <summary>İşlem sonucu. <c>TemporaryPassword</c> yalnızca bir kez gösterilir; hiçbir yerde saklanmaz veya loglanmaz.</summary>
public sealed record UserOperationResult(IReadOnlyList<AccountError> Errors, Guid? UserId = null, string? TemporaryPassword = null)
{
    public bool Succeeded => Errors.Count == 0;

    public static UserOperationResult Fail(params AccountError[] errors) => new(errors);
}

/// <summary>
/// Kullanıcı yönetimi (P0 §5, Architecture §5.5; İB 5.5). Yetki kuralları <see cref="UserManagementPolicy"/>'dedir;
/// yönetilemeyen hesap "yok" sayılır.
/// <list type="bullet">
/// <item>Oluşturma ve parola sıfırlamada 16 karakterlik geçici parola üretilir; ilk girişte değiştirmek zorunludur.</item>
/// <item>Pasifleştirme ve parola sıfırlama kullanıcının bütün oturumlarını hemen kapatır.</item>
/// <item>FamilyAdmin yalnızca kendi erişebildiği kütüphaneleri atar; diğer erişimlere dokunmaz.</item>
/// <item>Kimse kendi hesabını buradan yönetemez; bu yüzden en az bir etkin SuperAdmin her zaman kalır (P0 §5).</item>
/// </list>
/// </summary>
public sealed class UserManagementService(
    IMediaDbContext db,
    IUserAccounts accounts,
    ITwoFactorAccounts twoFactor,
    ICurrentUser currentUser,
    MediaAccess access,
    SessionService sessions,
    IMemoryCache cache,
    TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<UserListItem>> ListAsync(CancellationToken cancellationToken)
    {
        if (await ActorAsync(cancellationToken) is not { } actor)
        {
            return [];
        }

        var all = await accounts.ListAsync(cancellationToken);
        var names = all.ToDictionary(user => user.Id, user => user.DisplayName);
        var comparer = StringComparer.Create(CultureInfo.CurrentCulture, CompareOptions.IgnoreCase);
        return all
            .Where(user => UserManagementPolicy.CanSee(actor.Id, actor.Role, user))
            .OrderBy(user => user.DisplayName, comparer)
            .Select(user => new UserListItem(
                user.Id,
                user.UserName,
                user.DisplayName,
                user.Role,
                user.IsActive,
                user.LastLoginAt,
                user.ManagedByUserId is { } manager ? names.GetValueOrDefault(manager) : null,
                UserManagementPolicy.CanManage(actor.Id, actor.Role, user),
                user.TwoFactorEnabled))
            .ToList();
    }

    /// <summary>Yeni hesap formunun seçenekleri; kullanıcı yönetemiyorsa <see langword="null"/>.</summary>
    public async Task<UserFormOptions?> GetOptionsAsync(CancellationToken cancellationToken) =>
        await ActorAsync(cancellationToken) is { } actor ? await OptionsAsync(actor, cancellationToken) : null;

    /// <summary>Düzenleme ekranı; hesap yoksa veya yönetilemiyorsa <see langword="null"/> (404).</summary>
    public async Task<UserEditor?> GetEditorAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await ActorAsync(cancellationToken) is not { } actor
            || await accounts.FindAsync(userId, cancellationToken) is not { } target
            || !UserManagementPolicy.CanManage(actor.Id, actor.Role, target))
        {
            return null;
        }

        var libraryIds = await db.UserLibraryAccess.AsNoTracking()
            .Where(a => a.UserId == userId)
            .Select(a => a.LibraryId)
            .ToListAsync(cancellationToken);
        return new UserEditor(target, libraryIds, await OptionsAsync(actor, cancellationToken));
    }

    public async Task<UserOperationResult> CreateAsync(CreateUserRequest request, string? ipAddress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await ActorAsync(cancellationToken) is not { } actor || !UserManagementPolicy.CanManageUsers(actor.Role))
        {
            return UserOperationResult.Fail(AccountError.Forbidden);
        }

        if (!UserManagementPolicy.AssignableRoles(actor.Role).Contains(request.Role, StringComparer.Ordinal))
        {
            return UserOperationResult.Fail(AccountError.RoleNotAllowed);
        }

        var password = SecretCodes.NewTemporaryPassword();
        var restricted = UserManagementPolicy.HasRestrictedAccess(request.Role);
        var created = await accounts.CreateAsync(
            new NewUserAccount(request.UserName, request.DisplayName, password, CultureInfo.CurrentUICulture.Name, request.Role)
            {
                ManagedByUserId = await ResolveManagerAsync(actor, request.Role, request.ManagedByUserId, cancellationToken),
                MaxContentRatingAge = restricted ? request.MaxContentRatingAge : null,
                HideUnratedContent = restricted && request.HideUnratedContent,
                MustChangePassword = true,
            },
            cancellationToken);
        if (!created.Succeeded)
        {
            return new UserOperationResult(created.Errors);
        }

        var userId = created.UserId!.Value;
        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (restricted)
        {
            var assignable = await AssignableLibraryIdsAsync(cancellationToken);
            db.UserLibraryAccess.AddRange(request.LibraryIds.Distinct().Where(assignable.Contains)
                .Select(libraryId => new UserLibraryAccess(userId, libraryId, now)));
        }

        db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.UserCreated, now, actor.Id, "User", userId.ToString(), ipAddress));
        await db.SaveChangesAsync(cancellationToken);
        return new UserOperationResult([], userId, password);
    }

    public async Task<UserOperationResult> UpdateAsync(Guid userId, UpdateUserRequest request, string? ipAddress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await ActorAsync(cancellationToken) is not { } actor
            || await accounts.FindAsync(userId, cancellationToken) is not { } target
            || !UserManagementPolicy.CanManage(actor.Id, actor.Role, target))
        {
            return UserOperationResult.Fail(AccountError.NotFound);
        }

        if (!UserManagementPolicy.AssignableRoles(actor.Role).Contains(request.Role, StringComparer.Ordinal))
        {
            return UserOperationResult.Fail(AccountError.RoleNotAllowed);
        }

        var restricted = UserManagementPolicy.HasRestrictedAccess(request.Role);
        var manager = UserManagementPolicy.CanAssignManager(actor.Role)
            ? await ResolveManagerAsync(actor, request.Role, request.ManagedByUserId, cancellationToken)
            : target.ManagedByUserId;
        var errors = await accounts.UpdateAsync(
            userId,
            new UserAccountUpdate(
                request.DisplayName,
                request.Role,
                request.IsActive,
                UserManagementPolicy.IsFamilyMemberRole(request.Role) ? manager : null,
                restricted ? request.MaxContentRatingAge : null,
                restricted && request.HideUnratedContent,
                request.CanTranscode,
                request.MaxStreamingBitrate is > 0 ? request.MaxStreamingBitrate : null),
            cancellationToken);
        if (errors.Count > 0)
        {
            return new UserOperationResult(errors);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (restricted)
        {
            await ReplaceLibraryAccessAsync(userId, request.LibraryIds, now, cancellationToken);
        }

        db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.UserUpdated, now, actor.Id, "User", userId.ToString(), ipAddress));
        if (!string.Equals(target.Role, request.Role, StringComparison.Ordinal))
        {
            db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.UserRoleChanged, now, actor.Id, "User", userId.ToString(), ipAddress,
                JsonSerializer.Serialize(new { From = target.Role, To = request.Role })));
        }

        await db.SaveChangesAsync(cancellationToken);
        MediaAccess.Invalidate(cache, userId);
        if (target.IsActive && !request.IsActive)
        {
            await sessions.RevokeAllAsync(userId, actor.Id, ipAddress, cancellationToken);
        }

        return new UserOperationResult([], userId);
    }

    /// <summary>Yeni geçici parola üretir ve bütün oturumları kapatır.</summary>
    public async Task<UserOperationResult> ResetPasswordAsync(Guid userId, string? ipAddress, CancellationToken cancellationToken)
    {
        if (await ActorAsync(cancellationToken) is not { } actor
            || await accounts.FindAsync(userId, cancellationToken) is not { } target
            || !UserManagementPolicy.CanManage(actor.Id, actor.Role, target))
        {
            return UserOperationResult.Fail(AccountError.NotFound);
        }

        var password = SecretCodes.NewTemporaryPassword();
        var errors = await accounts.SetTemporaryPasswordAsync(userId, password, cancellationToken);
        if (errors.Count > 0)
        {
            return new UserOperationResult(errors);
        }

        await sessions.RevokeAllAsync(userId, actor.Id, ipAddress, cancellationToken);
        db.AuditLog.Add(AuditEntry.Create(
            AuditActor.User, AuditActions.UserPasswordReset, timeProvider.GetUtcNow().UtcDateTime, actor.Id, "User", userId.ToString(), ipAddress));
        await db.SaveChangesAsync(cancellationToken);
        return new UserOperationResult([], userId, password);
    }

    /// <summary>
    /// Kullanıcının 2FA'sını sıfırlar (P0 §5: kurtarma yollarından biri): anahtar ve kurtarma kodları silinir, oturumları
    /// kapatılır. Kullanıcı yeniden giriş yapınca 2FA'yı baştan kurabilir.
    /// </summary>
    public async Task<UserOperationResult> ResetTwoFactorAsync(Guid userId, string? ipAddress, CancellationToken cancellationToken)
    {
        if (await ManageableAsync(userId, cancellationToken) is not { } actor)
        {
            return UserOperationResult.Fail(AccountError.NotFound);
        }

        await twoFactor.DisableAsync(userId, cancellationToken);
        await sessions.RevokeAllAsync(userId, actor.Id, ipAddress, cancellationToken);
        db.AuditLog.Add(AuditEntry.Create(
            AuditActor.User, AuditActions.UserTwoFactorReset, timeProvider.GetUtcNow().UtcDateTime, actor.Id, "User", userId.ToString(), ipAddress));
        await db.SaveChangesAsync(cancellationToken);
        return new UserOperationResult([], userId);
    }

    /// <summary>
    /// Hesabı siler (P0 §5). Sayfa yeniden kimlik doğrulama ister (Architecture §5.4). Oturumlar, cihazlar, izleme verisi,
    /// kütüphane erişimleri, bildirimler ve oluşturduğu davetler silinir; denetim kayıtları kalır (kullanıcı kimliği boşaltılır).
    /// Kimse kendi hesabını buradan silemediği için en az bir SuperAdmin her zaman kalır.
    /// </summary>
    public async Task<UserOperationResult> DeleteAsync(Guid userId, string? ipAddress, CancellationToken cancellationToken)
    {
        if (await ManageableAsync(userId, cancellationToken) is not { } actor)
        {
            return UserOperationResult.Fail(AccountError.NotFound);
        }

        await accounts.DeleteAsync(userId, cancellationToken);
        db.AuditLog.Add(AuditEntry.Create(
            AuditActor.User, AuditActions.UserDeleted, timeProvider.GetUtcNow().UtcDateTime, actor.Id, "User", userId.ToString(), ipAddress));
        await db.SaveChangesAsync(cancellationToken);
        MediaAccess.Invalidate(cache, userId);
        return new UserOperationResult([], userId);
    }

    /// <summary>Geçerli kullanıcının atayabildiği kütüphaneler: yöneticiler için hepsi, FamilyAdmin için kendi erişimi.</summary>
    internal async Task<HashSet<Guid>> AssignableLibraryIdsAsync(CancellationToken cancellationToken) =>
        (await (await access.LibrariesAsync(cancellationToken)).Select(l => l.Id).ToListAsync(cancellationToken)).ToHashSet();

    /// <summary>
    /// Yeni erişim kümesi: atanabilir kütüphanelerde istenen seçim geçerlidir; geçerli kullanıcının atayamadığı mevcut
    /// erişimler korunur (FamilyAdmin başka bir yöneticinin verdiği erişimi kaldıramaz).
    /// </summary>
    private async Task ReplaceLibraryAccessAsync(Guid userId, IReadOnlyList<Guid> requested, DateTime now, CancellationToken cancellationToken)
    {
        var assignable = await AssignableLibraryIdsAsync(cancellationToken);
        var wanted = requested.Where(assignable.Contains).ToHashSet();
        var current = await db.UserLibraryAccess.Where(a => a.UserId == userId).ToListAsync(cancellationToken);

        db.UserLibraryAccess.RemoveRange(current.Where(a => assignable.Contains(a.LibraryId) && !wanted.Contains(a.LibraryId)));
        var existing = current.Select(a => a.LibraryId).ToHashSet();
        db.UserLibraryAccess.AddRange(wanted.Where(id => !existing.Contains(id)).Select(id => new UserLibraryAccess(userId, id, now)));
    }

    /// <summary>
    /// Bağlı FamilyAdmin: FamilyAdmin kendi oluşturduğunu kendine bağlar; yöneticinin seçtiği hesap gerçekten etkin bir
    /// FamilyAdmin olmalıdır. Yalnızca User ve Child bağlanabilir.
    /// </summary>
    internal async Task<Guid?> ResolveManagerAsync(UserActor actor, string role, Guid? requested, CancellationToken cancellationToken)
    {
        if (!UserManagementPolicy.IsFamilyMemberRole(role))
        {
            return null;
        }

        if (actor.Role == AppRoles.FamilyAdmin)
        {
            return actor.Id;
        }

        return requested is { } managerId
            && await accounts.FindAsync(managerId, cancellationToken) is { Role: AppRoles.FamilyAdmin, IsActive: true }
            ? managerId
            : null;
    }

    internal async Task<UserFormOptions> OptionsAsync(UserActor actor, CancellationToken cancellationToken)
    {
        var comparer = StringComparer.Create(CultureInfo.CurrentCulture, CompareOptions.IgnoreCase);
        var libraries = (await (await access.LibrariesAsync(cancellationToken))
                .Select(l => new NamedOption(l.Id, l.Name))
                .ToListAsync(cancellationToken))
            .OrderBy(l => l.Name, comparer)
            .ToList();
        var managers = UserManagementPolicy.CanAssignManager(actor.Role)
            ? (await accounts.ListAsync(cancellationToken))
                .Where(u => u.Role == AppRoles.FamilyAdmin && u.IsActive)
                .Select(u => new NamedOption(u.Id, u.DisplayName))
                .OrderBy(u => u.Name, comparer)
                .ToList()
            : [];
        var ages = await db.ContentRatings.AsNoTracking().OrderBy(r => r.SortOrder).Select(r => r.MinAge).ToListAsync(cancellationToken);
        return new UserFormOptions(UserManagementPolicy.AssignableRoles(actor.Role), libraries, managers, ages);
    }

    /// <summary>Hedef hesap varsa ve geçerli kullanıcı onu yönetebiliyorsa geçerli kullanıcı; aksi halde <see langword="null"/>.</summary>
    private async Task<UserActor?> ManageableAsync(Guid userId, CancellationToken cancellationToken) =>
        await ActorAsync(cancellationToken) is { } actor
        && await accounts.FindAsync(userId, cancellationToken) is { } target
        && UserManagementPolicy.CanManage(actor.Id, actor.Role, target)
            ? actor
            : null;

    /// <summary>Geçerli kullanıcı; yönetim yetkisi yoksa veya hesap pasifse <see langword="null"/>.</summary>
    internal async Task<UserActor?> ActorAsync(CancellationToken cancellationToken) =>
        await accounts.FindAsync(currentUser.UserId, cancellationToken) is { IsActive: true } user
        && UserManagementPolicy.CanManageUsers(user.Role)
            ? new UserActor(user.Id, user.Role)
            : null;
}
