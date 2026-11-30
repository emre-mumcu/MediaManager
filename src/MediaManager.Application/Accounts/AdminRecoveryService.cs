using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Application.Users;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Accounts;

public enum AdminRecoveryStatus
{
    Succeeded,
    UserNotFound,

    /// <summary>Kullanıcı SuperAdmin değil; araç yalnızca SuperAdmin hesaplarını kurtarır (P0 §5).</summary>
    NotSuperAdmin,
}

/// <summary>Kurtarma sonucu. <c>TemporaryPassword</c> yalnızca konsola yazılır; saklanmaz ve loglanmaz.</summary>
public sealed record AdminRecoveryResult(AdminRecoveryStatus Status, string? TemporaryPassword = null);

/// <summary>
/// Yönetici hesabı kurtarma (<c>reset-admin</c>, P0 §5, Architecture §5.7). Yalnızca sunucu bilgisayarında komut satırından
/// çalışır; ağ üzerinden bir karşılığı yoktur (CLAUDE.md §5).
/// <list type="bullet">
/// <item>16 karakterlik geçici parola; ilk girişte değiştirmek zorunlu.</item>
/// <item>2FA kapatılır (anahtar ve kurtarma kodları silinir), kilit kaldırılır, security stamp yenilenir.</item>
/// <item>Bütün oturumlar iptal edilir. Çalışan bir sunucu kendi önbelleği nedeniyle oturumu en geç 1 dakikada düşürür
/// (oturum doğrulama önbelleği ve security stamp aralığı).</item>
/// <item>Denetim kaydı <see cref="AuditActor.Cli"/> olarak yazılır.</item>
/// </list>
/// </summary>
public sealed class AdminRecoveryService(IMediaDbContext db, IUserAccounts accounts, ITwoFactorAccounts twoFactor, TimeProvider timeProvider)
{
    /// <summary>SuperAdmin kullanıcı adları (<c>--list</c>), sıralı.</summary>
    public async Task<IReadOnlyList<string>> ListSuperAdminsAsync(CancellationToken cancellationToken) =>
        (await accounts.ListAsync(cancellationToken))
            .Where(user => user.Role == AppRoles.SuperAdmin)
            .Select(user => user.UserName)
            .Order(StringComparer.Ordinal)
            .ToList();

    public async Task<AdminRecoveryResult> ResetAsync(string userName, CancellationToken cancellationToken)
    {
        if (await accounts.FindByUserNameAsync(userName, cancellationToken) is not { } user)
        {
            return new AdminRecoveryResult(AdminRecoveryStatus.UserNotFound);
        }

        if (user.Role != AppRoles.SuperAdmin)
        {
            return new AdminRecoveryResult(AdminRecoveryStatus.NotSuperAdmin);
        }

        var password = SecretCodes.NewTemporaryPassword();
        var errors = await accounts.SetTemporaryPasswordAsync(user.Id, password, cancellationToken);
        if (errors.Count > 0)
        {
            throw new InvalidOperationException($"Geçici parola atanamadı: {string.Join(", ", errors)}");
        }

        await twoFactor.DisableAsync(user.Id, cancellationToken);

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var sessions = await db.UserSessions.Where(s => s.UserId == user.Id && s.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var session in sessions)
        {
            session.Revoke(now);
        }

        db.AuditLog.Add(AuditEntry.Create(AuditActor.Cli, AuditActions.AdminRecovered, now, null, "User", user.Id.ToString()));
        await db.SaveChangesAsync(cancellationToken);
        return new AdminRecoveryResult(AdminRecoveryStatus.Succeeded, password);
    }
}
