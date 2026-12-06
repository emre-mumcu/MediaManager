using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Infrastructure.Backup;

/// <summary>
/// Geri yüklemeden sonraki ilk açılışta, migration'lardan sonra çalışır (ADR-0036): geri yükleme öncesi yedeği geri yüklenen veritabanına
/// kaydeder, audit kaydı yazar ve anahtarlar getirilemediyse bütün kullanıcıların 2FA'sını sıfırlar (Risks.md S8).
/// </summary>
public sealed class RestoreFinalizer(
    MediaDbContext db,
    AppPaths paths,
    IUserAccounts accounts,
    ITwoFactorAccounts twoFactor,
    TimeProvider timeProvider,
    ILogger<RestoreFinalizer> logger)
{
    public async Task FinalizeAsync(CancellationToken cancellationToken)
    {
        var markerPath = Path.Combine(paths.Data, RestoreFiles.AppliedMarkerFileName);
        if (RestoreFiles.ReadMarker(markerPath) is not { } marker)
        {
            return;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var users = await accounts.ListAsync(cancellationToken);
        Guid? userId = users.Any(user => user.Id == marker.UserId) ? marker.UserId : null;
        if (marker.PreRestoreBackupPath is { } preRestore && File.Exists(preRestore)
            && !await db.BackupRecords.AnyAsync(record => record.FilePath == preRestore, cancellationToken))
        {
            db.BackupRecords.Add(BackupRecord.Succeeded(
                BackupKind.PreRestore, preRestore, new FileInfo(preRestore).Length, verified: true, hasPortableKey: false, marker.RequestedAt, userId));
        }

        if (marker.ResetTwoFactor)
        {
            foreach (var user in users)
            {
                await twoFactor.DisableAsync(user.Id, cancellationToken);
            }
        }

        db.AuditLog.Add(AuditEntry.Create(
            userId is null ? AuditActor.System : AuditActor.User, AuditActions.BackupRestored, now, userId, "Backup", marker.BackupFileName,
            detailsJson: JsonSerializer.Serialize(new { marker.KeysSource, marker.ResetTwoFactor, marker.RequestedAt })));
        await db.SaveChangesAsync(cancellationToken);
        File.Delete(markerPath);
        logger.LogWarning(
            "Geri yükleme tamamlandı: {Backup} (anahtarlar: {KeysSource}, 2FA sıfırlandı: {ResetTwoFactor})",
            marker.BackupFileName, marker.KeysSource, marker.ResetTwoFactor);
    }
}
