using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Application.Jobs;
using MediaManager.Application.Settings;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MediaManager.Application.Backup;

/// <summary>Yedek geçmişi satırı.</summary>
public sealed record BackupRow(
    Guid Id, DateTime CreatedAt, BackupKind Kind, string FileName, long SizeBytes, BackupStatus Status, bool HasPortableKey, string? Error);

/// <summary>Yedekleme ekranı özeti.</summary>
public sealed record BackupOverview(
    IReadOnlyList<BackupRow> Backups, BackupPasswordStatus Password, string Directory, string DefaultDirectory, int KeepCount, int IntervalHours);

/// <summary>Ekrandan değiştirilen yedekleme ayarları.</summary>
public sealed record BackupSettings(string? Directory, int KeepCount, int IntervalHours);

/// <summary>
/// Yedekleme (İB 10.4, P0 §14). Manuel yedek iş kuyruğuna alınır, zamanlanmış yedeği <c>ScanScheduler</c> kuyruğa alır; ikisi de
/// <see cref="RunAsync"/> ile arka planda çalışır. Başarılı yedekten sonra son <see cref="BackupOptions.KeepCount"/> yedek dışındakiler silinir.
/// Yedek dizini kütüphane klasörlerinden birinin içinde olamaz (uygulama medya klasörlerine yazmaz).
/// </summary>
public sealed class BackupService(
    IMediaDbContext db,
    IBackupArchiver archiver,
    IBackupPassword password,
    ISettingsStore settings,
    IJobQueue queue,
    IOptionsMonitor<BackupOptions> options,
    TimeProvider timeProvider)
{
    public const int MinimumPasswordLength = 12;
    private const int HistoryLimit = 100;

    public async Task<BackupOverview> GetOverviewAsync(CancellationToken cancellationToken)
    {
        var records = await db.BackupRecords.AsNoTracking().OrderByDescending(r => r.CreatedAt).Take(HistoryLimit).ToListAsync(cancellationToken);
        var current = options.CurrentValue;
        return new BackupOverview(
            records.Select(r => new BackupRow(r.Id, r.CreatedAt, r.Kind, Path.GetFileName(r.FilePath), r.SizeBytes, r.Status, r.HasPortableKey, r.Error))
                .ToList(),
            password.Status(),
            TargetDirectory(),
            archiver.DefaultDirectory,
            current.KeepCount,
            current.IntervalHours);
    }

    /// <summary>Manuel yedeği kuyruğa alır; iş kimliğini döner.</summary>
    public Task<Guid> RequestAsync(Guid userId, CancellationToken cancellationToken) =>
        queue.EnqueueAsync(JobKind.Backup, JobPriority.High, targetId: null, userId, cancellationToken);

    /// <summary>Yedeği yazar, kaydeder ve saklama politikasını uygular. Başarısızlıkta kaydı ve audit'i yazıp istisnayı yeniden fırlatır.</summary>
    public async Task<BackupRecord> RunAsync(BackupKind kind, Guid? userId, IJobProgress? progress, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var directory = TargetDirectory();
        progress?.Report(0, null);
        BackupRecord record;
        try
        {
            var (path, result) = await archiver.CreateAsync(directory, now, cancellationToken);
            record = BackupRecord.Succeeded(kind, path, result.SizeBytes, result.Verified, result.HasPortableKey, now, userId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            db.BackupRecords.Add(BackupRecord.Failed(kind, directory, exception.Message, now, userId));
            Audit(AuditActions.BackupFailed, userId, now, null, new { Kind = kind.ToString() });
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }

        db.BackupRecords.Add(record);
        Audit(AuditActions.BackupCreated, userId, now, record.Id, new { Kind = kind.ToString(), record.SizeBytes, record.HasPortableKey });
        await db.SaveChangesAsync(cancellationToken);
        progress?.Report(0.9, null);
        await ApplyRetentionAsync(cancellationToken);
        progress?.Report(1, null);
        return record;
    }

    /// <summary>Yedekleme ayarlarını doğrular ve kaydeder. Hata anahtarları UiText <c>Backup.Error.*</c>.</summary>
    public async Task<IReadOnlyList<string>> SaveSettingsAsync(BackupSettings value, Guid userId, string? ipAddress, CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var directory = string.IsNullOrWhiteSpace(value.Directory) ? null : value.Directory.Trim();
        if (directory is not null)
        {
            if (!Path.IsPathFullyQualified(directory))
            {
                errors.Add("Backup.Error.DirectoryNotAbsolute");
            }
            else if (await IsInsideLibraryFolderAsync(directory, cancellationToken))
            {
                errors.Add("Backup.Error.DirectoryInLibrary");
            }
        }

        if (value.KeepCount is < 1 or > BackupOptions.MaxKeepCount)
        {
            errors.Add("Backup.Error.KeepCount");
        }

        if (value.IntervalHours is < 0 or > BackupOptions.MaxIntervalHours)
        {
            errors.Add("Backup.Error.Interval");
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var saved = new { Directory = directory ?? string.Empty, value.KeepCount, value.IntervalHours };
        await settings.SaveSectionAsync(BackupOptions.SectionName, saved, userId, cancellationToken);
        db.AuditLog.Add(AuditEntry.Create(
            AuditActor.User, AuditActions.BackupSettingsChanged, now, userId, ipAddress: ipAddress, detailsJson: JsonSerializer.Serialize(saved)));
        await db.SaveChangesAsync(cancellationToken);
        return [];
    }

    /// <summary>Yedek parolasını belirler veya değiştirir. Hata anahtarları UiText <c>Backup.Error.*</c>.</summary>
    public async Task<string?> SetPasswordAsync(string newPassword, string confirmation, Guid userId, string? ipAddress, CancellationToken cancellationToken)
    {
        if (newPassword.Length < MinimumPasswordLength)
        {
            return "Backup.Error.PasswordLength";
        }

        if (!string.Equals(newPassword, confirmation, StringComparison.Ordinal))
        {
            return "Backup.Error.PasswordMismatch";
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        await password.SetAsync(newPassword, now, cancellationToken);
        db.AuditLog.Add(AuditEntry.Create(AuditActor.User, AuditActions.BackupPasswordSet, now, userId, ipAddress: ipAddress));
        await db.SaveChangesAsync(cancellationToken);
        return null;
    }

    public async Task ClearPasswordAsync(Guid userId, string? ipAddress, CancellationToken cancellationToken)
    {
        password.Clear();
        db.AuditLog.Add(AuditEntry.Create(
            AuditActor.User, AuditActions.BackupPasswordCleared, timeProvider.GetUtcNow().UtcDateTime, userId, ipAddress: ipAddress));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Yedeklerin yazıldığı ve geri yüklenebilir yedeklerin listelendiği dizin.</summary>
    public string Directory => TargetDirectory();

    private string TargetDirectory() =>
        string.IsNullOrWhiteSpace(options.CurrentValue.Directory) ? archiver.DefaultDirectory : options.CurrentValue.Directory;

    private async Task ApplyRetentionAsync(CancellationToken cancellationToken)
    {
        var expired = await db.BackupRecords
            .Where(r => r.Status != BackupStatus.Failed)
            .OrderByDescending(r => r.CreatedAt)
            .Skip(options.CurrentValue.KeepCount)
            .ToListAsync(cancellationToken);
        foreach (var record in expired)
        {
            archiver.Delete(record.FilePath);
            db.BackupRecords.Remove(record);
        }

        if (expired.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<bool> IsInsideLibraryFolderAsync(string directory, CancellationToken cancellationToken)
    {
        var target = WithSeparator(Path.GetFullPath(directory));
        var folders = await db.LibraryFolders.AsNoTracking().Select(f => f.Path).ToListAsync(cancellationToken);
        return folders.Any(folder =>
        {
            var root = WithSeparator(folder);
            return target.StartsWith(root, StringComparison.OrdinalIgnoreCase) || root.StartsWith(target, StringComparison.OrdinalIgnoreCase);
        });
    }

    private static string WithSeparator(string path) =>
        Path.EndsInDirectorySeparator(path) ? path : path + Path.DirectorySeparatorChar;

    private void Audit(string action, Guid? userId, DateTime now, Guid? recordId, object details) =>
        db.AuditLog.Add(AuditEntry.Create(
            userId is null ? AuditActor.System : AuditActor.User, action, now, userId, "Backup", recordId?.ToString(),
            detailsJson: JsonSerializer.Serialize(details)));
}

/// <summary>Yedek işi (<see cref="JobKind.Backup"/>): isteyen kullanıcı varsa manuel, yoksa zamanlanmış yedek.</summary>
public sealed class BackupJobHandler(BackupService backups) : IBackgroundJobHandler
{
    public JobKind Kind => JobKind.Backup;

    public Task ExecuteAsync(BackgroundJob job, IJobProgress progress, CancellationToken cancellationToken) =>
        backups.RunAsync(job.RequestedByUserId is null ? BackupKind.Scheduled : BackupKind.Manual, job.RequestedByUserId, progress, cancellationToken);
}
