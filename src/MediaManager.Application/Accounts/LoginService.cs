using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Domain.Operations;

namespace MediaManager.Application.Accounts;

/// <summary>Giriş sonucu; başarılıysa istemcinin cihaz çerezine yazılacak cihaz kimliği.</summary>
public sealed record LoginResult(SignInAttempt Attempt, Guid? DeviceId);

/// <summary>
/// Giriş ve çıkış (P0 §5, Architecture §5.1–5.2): parola denetimi (kilitleme Identity'dedir: 5 deneme → 15 dk), sunucu
/// tarafı oturum (ADR-0014), kimlik çerezi ve denetim kaydı. Parola hiçbir zaman loglanmaz veya kaydedilmez (CLAUDE.md §5).
/// </summary>
public sealed class LoginService(IMediaDbContext db, ISignInService signIn, SessionService sessions, TimeProvider timeProvider)
{
    private const int MaxLoggedUserNameLength = 64;

    public async Task<LoginResult> LoginAsync(string userName, string password, bool remember, ClientInfo client, CancellationToken cancellationToken)
    {
        var attempt = await signIn.CheckPasswordAsync(userName.Trim(), password, cancellationToken);
        var now = timeProvider.GetUtcNow().UtcDateTime;

        if (attempt.Outcome != SignInOutcome.Succeeded)
        {
            db.AuditLog.Add(AuditEntry.Create(
                AuditActor.System,
                AuditActions.LoginFailed,
                now,
                attempt.UserId,
                ipAddress: client.IpAddress,
                // Kullanıcı adı gizli değildir ve saldırı izlemeye yarar; parola asla yazılmaz.
                detailsJson: JsonSerializer.Serialize(new { userName = Truncate(userName.Trim()), outcome = attempt.Outcome.ToString() })));
            await db.SaveChangesAsync(cancellationToken);
            return new LoginResult(attempt, null);
        }

        var userId = attempt.UserId!.Value;
        var (sessionId, deviceId) = await sessions.StartAsync(userId, client, cancellationToken);
        await signIn.SignInAsync(userId, sessionId, remember);

        db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.LoginSucceeded, now, userId, ipAddress: client.IpAddress));
        await db.SaveChangesAsync(cancellationToken);
        return new LoginResult(attempt, deviceId);
    }

    /// <summary>Çıkış: oturum kaydı kapatılır, çerez silinir.</summary>
    public async Task LogoutAsync(Guid userId, Guid? sessionId, string? ipAddress, CancellationToken cancellationToken)
    {
        if (sessionId is { } id)
        {
            await sessions.RevokeAsync(userId, id, ipAddress, cancellationToken);
        }

        await signIn.SignOutAsync();
        db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.Logout, timeProvider.GetUtcNow().UtcDateTime, userId, ipAddress: ipAddress));
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string Truncate(string value) => value.Length <= MaxLoggedUserNameLength ? value : value[..MaxLoggedUserNameLength];
}
