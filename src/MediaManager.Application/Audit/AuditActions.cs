namespace MediaManager.Application.Audit;

/// <summary>Denetim kaydı eylem adları (Database-Design §3.7): noktalı küçük harf, ör. <c>auth.login.failed</c>.</summary>
public static class AuditActions
{
    public const string SetupCompleted = "setup.completed";
    public const string LoginSucceeded = "auth.login.succeeded";
    public const string LoginFailed = "auth.login.failed";
    public const string Logout = "auth.logout";
    public const string SessionRevoked = "auth.session.revoked";
    public const string PasswordChanged = "auth.password.changed";
}
