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
    public const string UserCreated = "user.created";
    public const string UserUpdated = "user.updated";
    public const string UserRoleChanged = "user.role.changed";
    public const string UserPasswordReset = "user.password.reset";
    public const string InvitationCreated = "invitation.created";
    public const string InvitationRevoked = "invitation.revoked";
    public const string InvitationRedeemed = "invitation.redeemed";
    public const string TwoFactorEnabled = "auth.2fa.enabled";
    public const string TwoFactorDisabled = "auth.2fa.disabled";
    public const string RecoveryCodesRegenerated = "auth.2fa.recovery_codes";
    public const string TrustedDevicesForgotten = "auth.2fa.trusted_devices_forgotten";
    public const string Reauthenticated = "auth.reauthenticated";
    public const string ReauthenticationFailed = "auth.reauth.failed";
    public const string UserTwoFactorReset = "user.2fa.reset";
    public const string UserDeleted = "user.deleted";
    public const string SecuritySettingsChanged = "settings.security.changed";
    public const string ServerSettingsChanged = "settings.server.changed";
    public const string LibraryDeleted = "library.deleted";
    public const string LibraryFolderRemoved = "library.folder.removed";
    public const string BackupCreated = "backup.created";
    public const string BackupFailed = "backup.failed";
    public const string BackupSettingsChanged = "backup.settings.changed";
    public const string BackupPasswordSet = "backup.password.set";
    public const string BackupPasswordCleared = "backup.password.cleared";
    public const string BackupRestored = "backup.restored";
    public const string AdminRecovered = "cli.reset_admin";
    public const string DataRootChanged = "settings.data_root.changed";
}
