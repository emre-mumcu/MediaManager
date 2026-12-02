using MediaManager.Application.Abstractions;
using MediaManager.Application.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MediaManager.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace MediaManager.Infrastructure.Identity;

/// <summary>
/// Kullanıcı hesaplarının Identity ile oluşturulması. Identity hata kodları dile bağımsız <see cref="AccountError"/>
/// değerlerine çevrilir (ADR-0031); parola hiçbir koşulda loglanmaz (CLAUDE.md §5).
/// </summary>
internal sealed class UserAccounts(
    UserManager<ApplicationUser> users,
    MediaDbContext db,
    TimeProvider timeProvider,
    ILogger<UserAccounts> logger) : IUserAccounts
{
    public Task<bool> AnyAsync(CancellationToken cancellationToken) => users.Users.AnyAsync(cancellationToken);

    public async Task<AccountResult> CreateAsync(NewUserAccount account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        var userName = account.UserName.Trim();
        var displayName = account.DisplayName.Trim();

        var errors = new List<AccountError>();
        if (userName.Length is 0 or > ApplicationUser.MaxUserNameLength || userName.Any(char.IsWhiteSpace))
        {
            errors.Add(AccountError.UserNameInvalid);
        }

        if (displayName.Length is 0 or > ApplicationUser.MaxDisplayNameLength)
        {
            errors.Add(AccountError.DisplayNameInvalid);
        }

        if (errors.Count > 0)
        {
            return new AccountResult(null, errors);
        }

        var user = new ApplicationUser
        {
            UserName = userName,
            DisplayName = displayName,
            PreferredCulture = account.Culture,
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime,
            ManagedByUserId = account.ManagedByUserId,
            MaxContentRatingAge = account.MaxContentRatingAge,
            HideUnratedContent = account.HideUnratedContent,
            MustChangePassword = account.MustChangePassword,
        };

        var created = await users.CreateAsync(user, account.Password);
        if (!created.Succeeded)
        {
            return new AccountResult(null, Map(created.Errors));
        }

        var role = await users.AddToRoleAsync(user, account.Role);
        if (!role.Succeeded)
        {
            await users.DeleteAsync(user);
            return new AccountResult(null, Map(role.Errors));
        }

        logger.LogInformation("Kullanıcı oluşturuldu: {UserId} ({Role})", user.Id, account.Role);
        return new AccountResult(user.Id, []);
    }

    public async Task<AccessProfile?> GetAccessProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        return user is { IsActive: true }
            ? new AccessProfile((await users.GetRolesAsync(user)).ToList(), user.MaxContentRatingAge, user.HideUnratedContent, user.CanTranscode, user.MaxStreamingBitrate)
            : null;
    }

    public async Task<Guid?> FirstInRoleAsync(string role, CancellationToken cancellationToken) =>
        (await users.GetUsersInRoleAsync(role)).OrderBy(user => user.CreatedAt).Select(user => (Guid?)user.Id).FirstOrDefault();

    public async Task<IReadOnlyList<AccountError>> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return [AccountError.Invalid];
        }

        // ChangePasswordAsync security stamp'i yeniler: diğer çerezler en geç 1 dakikada geçersiz olur.
        var result = await users.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded)
        {
            return Map(result.Errors);
        }

        if (user.MustChangePassword)
        {
            user.MustChangePassword = false;
            await users.UpdateAsync(user);
        }

        logger.LogInformation("Parola değiştirildi: {UserId}", user.Id);
        return [];
    }

    public async Task<IReadOnlyList<UserAccountInfo>> ListAsync(CancellationToken cancellationToken) =>
        await QueryInfo(db.Users.AsNoTracking()).ToListAsync(cancellationToken);

    public async Task<UserAccountInfo?> FindAsync(Guid userId, CancellationToken cancellationToken) =>
        await QueryInfo(db.Users.AsNoTracking().Where(user => user.Id == userId)).SingleOrDefaultAsync(cancellationToken);

    public async Task<UserAccountInfo?> FindByUserNameAsync(string userName, CancellationToken cancellationToken)
    {
        var normalized = users.NormalizeName(userName.Trim());
        return await QueryInfo(db.Users.AsNoTracking().Where(user => user.NormalizedUserName == normalized)).SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AccountError>> UpdateAsync(Guid userId, UserAccountUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return [AccountError.NotFound];
        }

        var displayName = update.DisplayName.Trim();
        if (displayName.Length is 0 or > ApplicationUser.MaxDisplayNameLength)
        {
            return [AccountError.DisplayNameInvalid];
        }

        var currentRoles = await users.GetRolesAsync(user);
        var roleChanged = !(currentRoles.Count == 1 && string.Equals(currentRoles[0], update.Role, StringComparison.Ordinal));
        var deactivated = user.IsActive && !update.IsActive;

        user.DisplayName = displayName;
        user.IsActive = update.IsActive;
        user.ManagedByUserId = update.ManagedByUserId;
        user.MaxContentRatingAge = update.MaxContentRatingAge;
        user.HideUnratedContent = update.HideUnratedContent;
        user.CanTranscode = update.CanTranscode;
        user.MaxStreamingBitrate = update.MaxStreamingBitrate;
        var updated = await users.UpdateAsync(user);
        if (!updated.Succeeded)
        {
            return Map(updated.Errors);
        }

        if (roleChanged)
        {
            var removed = await users.RemoveFromRolesAsync(user, currentRoles);
            var added = removed.Succeeded ? await users.AddToRoleAsync(user, update.Role) : removed;
            if (!added.Succeeded)
            {
                return Map(added.Errors);
            }
        }

        if (roleChanged || deactivated)
        {
            // Rol ve etkinlik çerezdeki claim'lerde de durur; yeni stamp eski çerezleri en geç 1 dakikada geçersiz kılar.
            await users.UpdateSecurityStampAsync(user);
        }

        logger.LogInformation("Kullanıcı güncellendi: {UserId} ({Role}, etkin: {IsActive})", user.Id, update.Role, update.IsActive);
        return [];
    }

    public async Task<IReadOnlyList<AccountError>> SetTemporaryPasswordAsync(Guid userId, string password, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return [AccountError.NotFound];
        }

        foreach (var validator in users.PasswordValidators)
        {
            var valid = await validator.ValidateAsync(users, user, password);
            if (!valid.Succeeded)
            {
                return Map(valid.Errors);
            }
        }

        // RemovePasswordAsync security stamp'i yeniler.
        var removed = await users.RemovePasswordAsync(user);
        var added = removed.Succeeded ? await users.AddPasswordAsync(user, password) : removed;
        if (!added.Succeeded)
        {
            return Map(added.Errors);
        }

        user.MustChangePassword = true;
        await users.UpdateAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        logger.LogInformation("Geçici parola atandı: {UserId}", user.Id);
        return [];
    }

    public async Task DeleteAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await users.FindByIdAsync(userId.ToString()) is { } user)
        {
            await users.DeleteAsync(user);
            logger.LogInformation("Kullanıcı silindi: {UserId}", userId);
        }
    }

    /// <summary>Kullanıcı ve (tek) rolü; rolü olmayan hesap boş rol adıyla gelir.</summary>
    private IQueryable<UserAccountInfo> QueryInfo(IQueryable<ApplicationUser> source) =>
        from user in source
        let role = (from userRole in db.UserRoles
                    join r in db.Roles on userRole.RoleId equals r.Id
                    where userRole.UserId == user.Id
                    select r.Name).FirstOrDefault()
        select new UserAccountInfo(
            user.Id,
            user.UserName!,
            user.DisplayName,
            role ?? string.Empty,
            user.IsActive,
            user.ManagedByUserId,
            user.MaxContentRatingAge,
            user.HideUnratedContent,
            user.CreatedAt,
            user.LastLoginAt,
            user.TwoFactorEnabled,
            user.CanTranscode,
            user.MaxStreamingBitrate);

    private List<AccountError> Map(IEnumerable<IdentityError> identityErrors)
    {
        var errors = new List<AccountError>();
        foreach (var error in identityErrors)
        {
            var mapped = error.Code switch
            {
                nameof(IdentityErrorDescriber.InvalidUserName) => AccountError.UserNameInvalid,
                nameof(IdentityErrorDescriber.DuplicateUserName) => AccountError.UserNameTaken,
                nameof(IdentityErrorDescriber.PasswordTooShort) => AccountError.PasswordTooShort,
                nameof(IdentityErrorDescriber.PasswordMismatch) => AccountError.CurrentPasswordIncorrect,
                _ => AccountError.Invalid,
            };

            if (mapped == AccountError.Invalid)
            {
                logger.LogWarning("Beklenmeyen hesap hatası: {Code}", error.Code);
            }

            if (!errors.Contains(mapped))
            {
                errors.Add(mapped);
            }
        }

        return errors;
    }
}
