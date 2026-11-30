using MediaManager.Application.Abstractions;
using MediaManager.Application.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Infrastructure.Identity;

/// <summary>
/// Kullanıcı hesaplarının Identity ile oluşturulması. Identity hata kodları dile bağımsız <see cref="AccountError"/>
/// değerlerine çevrilir (ADR-0031); parola hiçbir koşulda loglanmaz (CLAUDE.md §5).
/// </summary>
internal sealed class UserAccounts(
    UserManager<ApplicationUser> users,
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
            ? new AccessProfile((await users.GetRolesAsync(user)).ToList(), user.MaxContentRatingAge, user.HideUnratedContent)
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
