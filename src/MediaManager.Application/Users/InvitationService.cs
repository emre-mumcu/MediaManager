using System.Globalization;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Domain.Accounts;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Users;

public sealed record CreateInvitationRequest(
    string Role,
    IReadOnlyList<Guid> LibraryIds,
    int? MaxContentRatingAge,
    bool HideUnratedContent,
    Guid? ManagedByUserId);

/// <summary>Oluşturulan davet. <c>Code</c> yalnızca bir kez gösterilir; veritabanında özeti durur.</summary>
public sealed record InvitationCreated(Guid Id, string Code, DateTime ExpiresAt);

/// <summary>Bekleyen (kullanılmamış, süresi dolmamış) davet.</summary>
public sealed record InvitationSummary(
    Guid Id,
    string Role,
    IReadOnlyList<string> Libraries,
    int? MaxContentRatingAge,
    string CreatedBy,
    DateTime CreatedAt,
    DateTime ExpiresAt);

public sealed record InvitationResult(IReadOnlyList<AccountError> Errors, InvitationCreated? Invitation = null)
{
    public bool Succeeded => Errors.Count == 0;
}

/// <summary>Davet koduyla kayıt formu.</summary>
public sealed record RegisterRequest(string Code, string UserName, string DisplayName, string Password, string ConfirmPassword, string Culture);

/// <summary>
/// Davet kodları (P0 §5, Architecture §5.6; İB 5.5). Açık kayıt yoktur: hesap yalnızca yöneticinin oluşturduğu tek
/// kullanımlık, 7 gün geçerli kodla açılır. Yetki kuralları kullanıcı oluşturmayla aynıdır (<see cref="UserManagementPolicy"/>):
/// FamilyAdmin yalnızca User/Child davet eder, yeni hesap ona bağlanır ve yalnızca kendi kütüphanelerini verebilir.
/// </summary>
public sealed class InvitationService(
    IMediaDbContext db,
    IUserAccounts accounts,
    UserManagementService users,
    TimeProvider timeProvider)
{
    public async Task<InvitationResult> CreateAsync(CreateInvitationRequest request, string? ipAddress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await users.ActorAsync(cancellationToken) is not { } actor)
        {
            return new InvitationResult([AccountError.Forbidden]);
        }

        if (!UserManagementPolicy.AssignableRoles(actor.Role).Contains(request.Role, StringComparer.Ordinal))
        {
            return new InvitationResult([AccountError.RoleNotAllowed]);
        }

        var restricted = UserManagementPolicy.HasRestrictedAccess(request.Role);
        var assignable = await users.AssignableLibraryIdsAsync(cancellationToken);
        var code = SecretCodes.NewInvitationCode();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var invitation = Invitation.Create(
            SecretCodes.HashInvitationCode(code),
            request.Role,
            actor.Id,
            await users.ResolveManagerAsync(actor, request.Role, request.ManagedByUserId, cancellationToken),
            restricted ? request.LibraryIds.Where(assignable.Contains) : [],
            restricted ? request.MaxContentRatingAge : null,
            restricted && request.HideUnratedContent,
            now,
            Invitation.DefaultLifetime);

        db.Invitations.Add(invitation);
        db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.InvitationCreated, now, actor.Id, "Invitation", invitation.Id.ToString(), ipAddress));
        await db.SaveChangesAsync(cancellationToken);
        return new InvitationResult([], new InvitationCreated(invitation.Id, code, invitation.ExpiresAt));
    }

    /// <summary>Bekleyen davetler: yöneticiler hepsini, FamilyAdmin yalnızca kendi oluşturduklarını görür.</summary>
    public async Task<IReadOnlyList<InvitationSummary>> ListPendingAsync(CancellationToken cancellationToken)
    {
        if (await users.ActorAsync(cancellationToken) is not { } actor)
        {
            return [];
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var invitations = await Visible(actor)
            .Where(i => i.UsedAt == null && i.ExpiresAt > now)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(cancellationToken);
        var libraryNames = await db.MediaLibraries.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name, cancellationToken);
        var userNames = (await accounts.ListAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.DisplayName);
        var comparer = StringComparer.Create(CultureInfo.CurrentCulture, CompareOptions.IgnoreCase);

        return invitations
            .Select(i => new InvitationSummary(
                i.Id,
                i.Role,
                i.LibraryIds.Where(libraryNames.ContainsKey).Select(id => libraryNames[id]).Order(comparer).ToList(),
                i.MaxContentRatingAge,
                userNames.GetValueOrDefault(i.CreatedByUserId, string.Empty),
                i.CreatedAt,
                i.ExpiresAt))
            .ToList();
    }

    /// <summary>Bekleyen daveti iptal eder (siler); görülemeyen davet için <see langword="false"/>.</summary>
    public async Task<bool> RevokeAsync(Guid invitationId, string? ipAddress, CancellationToken cancellationToken)
    {
        if (await users.ActorAsync(cancellationToken) is not { } actor
            || await Visible(actor).AsTracking().SingleOrDefaultAsync(i => i.Id == invitationId && i.UsedAt == null, cancellationToken) is not { } invitation)
        {
            return false;
        }

        db.Invitations.Remove(invitation);
        db.AuditLog.Add(AuditEntry.Create(
            AuditActor.User, AuditActions.InvitationRevoked, timeProvider.GetUtcNow().UtcDateTime, actor.Id, "Invitation", invitationId.ToString(), ipAddress));
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// Davet koduyla hesap açar (oturumsuz). Geçersiz, kullanılmış ve süresi dolmuş kodlar aynı hatayı verir. Kodun
    /// aynı anda iki kez kullanılması eşzamanlılık damgasıyla engellenir; kaybeden kaydın hesabı geri alınır.
    /// </summary>
    public async Task<IReadOnlyList<AccountError>> RegisterAsync(RegisterRequest request, string? ipAddress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.Equals(request.Password, request.ConfirmPassword, StringComparison.Ordinal))
        {
            return [AccountError.PasswordMismatch];
        }

        var hash = SecretCodes.HashInvitationCode(request.Code);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var invitation = await db.Invitations.SingleOrDefaultAsync(i => i.CodeHash == hash, cancellationToken);
        if (invitation is null || !invitation.IsUsable(now))
        {
            return [AccountError.InvitationInvalid];
        }

        var created = await accounts.CreateAsync(
            new NewUserAccount(request.UserName, request.DisplayName, request.Password, request.Culture, invitation.Role)
            {
                ManagedByUserId = invitation.ManagedByUserId,
                MaxContentRatingAge = invitation.MaxContentRatingAge,
                HideUnratedContent = invitation.HideUnratedContent,
            },
            cancellationToken);
        if (!created.Succeeded)
        {
            return created.Errors;
        }

        var userId = created.UserId!.Value;
        var existing = await db.MediaLibraries.AsNoTracking().Where(l => invitation.LibraryIds.Contains(l.Id)).Select(l => l.Id).ToListAsync(cancellationToken);
        invitation.TryUse(userId, now);
        db.UserLibraryAccess.AddRange(existing.Select(libraryId => new UserLibraryAccess(userId, libraryId, now)));
        db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.InvitationRedeemed, now, userId, "Invitation", invitation.Id.ToString(), ipAddress));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await accounts.DeleteAsync(userId, CancellationToken.None);
            return [AccountError.InvitationInvalid];
        }

        return [];
    }

    private IQueryable<Invitation> Visible(UserActor actor) =>
        UserManagementPolicy.IsAdministrator(actor.Role)
            ? db.Invitations.AsNoTracking()
            : db.Invitations.AsNoTracking().Where(i => i.CreatedByUserId == actor.Id);
}
