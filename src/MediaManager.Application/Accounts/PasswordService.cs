using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Domain.Operations;

namespace MediaManager.Application.Accounts;

/// <summary>
/// Kullanıcının kendi parolasını değiştirmesi (Architecture §5.2). Başarılı değişimde security stamp yenilenir (Identity),
/// diğer bütün oturumlar kapatılır ve geçerli oturumun çerezi yeniden verilir; zorunlu parola değişikliği bayrağı kalkar.
/// </summary>
public sealed class PasswordService(
    IMediaDbContext db,
    IUserAccounts accounts,
    ISignInService signIn,
    SessionService sessions,
    TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<AccountError>> ChangeAsync(
        Guid userId,
        Guid sessionId,
        string currentPassword,
        string newPassword,
        string confirmPassword,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
        {
            return [AccountError.PasswordMismatch];
        }

        var errors = await accounts.ChangePasswordAsync(userId, currentPassword, newPassword, cancellationToken);
        if (errors.Count > 0)
        {
            return errors;
        }

        await sessions.RevokeOthersAsync(userId, sessionId, ipAddress, cancellationToken);
        await signIn.RefreshAsync(userId, sessionId);
        db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.PasswordChanged, timeProvider.GetUtcNow().UtcDateTime, userId, ipAddress: ipAddress));
        await db.SaveChangesAsync(cancellationToken);
        return [];
    }
}
