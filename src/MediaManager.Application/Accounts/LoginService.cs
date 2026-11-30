using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Domain.Operations;

namespace MediaManager.Application.Accounts;

/// <summary>Giriş sonucu; başarılıysa istemcinin cihaz çerezine yazılacak cihaz kimliği.</summary>
public sealed record LoginResult(SignInAttempt Attempt, Guid? DeviceId);

/// <summary>
/// Giriş, ikinci adım (2FA), yeniden kimlik doğrulama ve çıkış (P0 §5, Architecture §5.1–5.4): parola denetimi
/// (kilitleme Identity'dedir: 5 deneme → 15 dk; 2FA kodları da sayılır), sunucu tarafı oturum (ADR-0014), kimlik çerezi ve
/// denetim kaydı. Parola ve kodlar hiçbir zaman loglanmaz veya kaydedilmez (CLAUDE.md §5).
/// </summary>
public sealed class LoginService(IMediaDbContext db, ISignInService signIn, SessionService sessions, TimeProvider timeProvider)
{
    private const int MaxLoggedUserNameLength = 64;

    /// <summary>
    /// Birinci adım. 2FA gerekiyorsa oturum açılmaz; ikinci adımı bekleyen giriş kısa ömürlü çereze yazılır ve sonuç
    /// <see cref="SignInOutcome.RequiresTwoFactor"/> olur.
    /// </summary>
    public async Task<LoginResult> LoginAsync(string userName, string password, bool remember, ClientInfo client, CancellationToken cancellationToken)
    {
        var attempt = await signIn.CheckPasswordAsync(userName.Trim(), password, cancellationToken);
        switch (attempt.Outcome)
        {
            case SignInOutcome.Succeeded:
                return new LoginResult(attempt, await CompleteAsync(attempt.UserId!.Value, remember, client, cancellationToken));
            case SignInOutcome.RequiresTwoFactor:
                await signIn.BeginTwoFactorAsync(attempt.UserId!.Value, remember);
                return new LoginResult(attempt, null);
            default:
                await AuditFailureAsync(attempt.UserId, client.IpAddress, new { userName = Truncate(userName.Trim()), outcome = attempt.Outcome.ToString() }, cancellationToken);
                return new LoginResult(attempt, null);
        }
    }

    /// <summary>
    /// İkinci adım: authenticator kodu veya kurtarma kodu. Bekleyen giriş yoksa (süresi doldu) <see cref="SignInOutcome.NotAllowed"/>.
    /// </summary>
    public async Task<LoginResult> CompleteTwoFactorAsync(string code, bool isRecoveryCode, bool rememberClient, ClientInfo client, CancellationToken cancellationToken)
    {
        if (await signIn.GetPendingTwoFactorAsync() is not { } pending)
        {
            return new LoginResult(new SignInAttempt(SignInOutcome.NotAllowed, null, null), null);
        }

        var outcome = await signIn.VerifyTwoFactorAsync(pending.UserId, code, isRecoveryCode, rememberClient);
        var attempt = new SignInAttempt(outcome, pending.UserId, null);
        if (outcome != SignInOutcome.Succeeded)
        {
            await AuditFailureAsync(pending.UserId, client.IpAddress, new { step = isRecoveryCode ? "recovery-code" : "authenticator", outcome = outcome.ToString() }, cancellationToken);
            return new LoginResult(attempt, null);
        }

        return new LoginResult(attempt, await CompleteAsync(pending.UserId, pending.Remember, client, cancellationToken));
    }

    /// <summary>
    /// Yeniden kimlik doğrulama (Architecture §5.4): parola ve 2FA açıksa authenticator kodu. Başarılıysa çerezdeki kimlik
    /// doğrulama zamanı yenilenir.
    /// </summary>
    public async Task<SignInOutcome> ReauthenticateAsync(Guid userId, Guid sessionId, string password, string? code, string? ipAddress, CancellationToken cancellationToken)
    {
        var outcome = await signIn.ReauthenticateAsync(userId, password, code);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (outcome == SignInOutcome.Succeeded)
        {
            await signIn.RefreshAsync(userId, sessionId, reauthenticated: true);
            db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.Reauthenticated, now, userId, ipAddress: ipAddress));
        }
        else
        {
            db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.ReauthenticationFailed, now, userId, ipAddress: ipAddress,
                detailsJson: JsonSerializer.Serialize(new { outcome = outcome.ToString() })));
        }

        await db.SaveChangesAsync(cancellationToken);
        return outcome;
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

    /// <summary>Oturum kaydı, kimlik çerezi ve başarılı giriş kaydı; cihaz kimliğini döndürür.</summary>
    private async Task<Guid> CompleteAsync(Guid userId, bool remember, ClientInfo client, CancellationToken cancellationToken)
    {
        var (sessionId, deviceId) = await sessions.StartAsync(userId, client, cancellationToken);
        await signIn.SignInAsync(userId, sessionId, remember);
        db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.LoginSucceeded, timeProvider.GetUtcNow().UtcDateTime, userId, ipAddress: client.IpAddress));
        await db.SaveChangesAsync(cancellationToken);
        return deviceId;
    }

    /// <summary>Kullanıcı adı gizli değildir ve saldırı izlemeye yarar; parola ve kod asla yazılmaz.</summary>
    private async Task AuditFailureAsync(Guid? userId, string? ipAddress, object details, CancellationToken cancellationToken)
    {
        db.AuditLog.Add(AuditEntry.Create(
            AuditActor.System,
            AuditActions.LoginFailed,
            timeProvider.GetUtcNow().UtcDateTime,
            userId,
            ipAddress: ipAddress,
            detailsJson: JsonSerializer.Serialize(details)));
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string Truncate(string value) => value.Length <= MaxLoggedUserNameLength ? value : value[..MaxLoggedUserNameLength];
}
