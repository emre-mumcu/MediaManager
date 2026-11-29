namespace MediaManager.Application.Audit;

/// <summary>Denetim kaydı eylem adları (Database-Design §3.7): noktalı küçük harf, ör. <c>auth.login.failed</c>.</summary>
public static class AuditActions
{
    public const string SetupCompleted = "setup.completed";
}
