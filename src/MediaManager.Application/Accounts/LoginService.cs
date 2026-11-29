using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Domain.Operations;

namespace MediaManager.Application.Accounts;

/// <summary>
/// Giriş ve çıkış kullanım senaryoları (P0 §5, Architecture §5.1–5.2): parola ile giriş, kilitleme (Identity, 5 deneme →
/// 15 dk) ve denetim kaydı. Parola hiçbir zaman loglanmaz veya denetim kaydına yazılmaz (CLAUDE.md §5).
/// </summary>
public sealed class LoginService(IMediaDbContext db, ISignInService signIn, TimeProvider timeProvider)
{
    public async Task<SignInAttempt> LoginAsync(string userName, string password, bool remember, string? ipAddress, CancellationToken cancellationToken)
    {
        var attempt = await signIn.PasswordSignInAsync(userName.Trim(), password, remember, cancellationToken);

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var entry = attempt.Outcome == SignInOutcome.Succeeded
            ? AuditEntry.Create(AuditActor.User, AuditActions.LoginSucceeded, now, attempt.UserId, ipAddress: ipAddress)
            : AuditEntry.Create(
                AuditActor.System,
                AuditActions.LoginFailed,
                now,
                attempt.UserId,
                ipAddress: ipAddress,
                // Kullanıcı adı gizli değildir ve saldırı izlemeye yarar; parola asla yazılmaz.
                detailsJson: JsonSerializer.Serialize(new { userName = Truncate(userName.Trim()), outcome = attempt.Outcome.ToString() }));
        db.AuditLog.Add(entry);
        await db.SaveChangesAsync(cancellationToken);

        return attempt;
    }

    public async Task LogoutAsync(Guid userId, string? ipAddress, CancellationToken cancellationToken)
    {
        await signIn.SignOutAsync();
        db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.Logout, timeProvider.GetUtcNow().UtcDateTime, userId, ipAddress: ipAddress));
        await db.SaveChangesAsync(cancellationToken);
    }

    private const int MaxLoggedUserNameLength = 64;

    private static string Truncate(string value) => value.Length <= MaxLoggedUserNameLength ? value : value[..MaxLoggedUserNameLength];
}
