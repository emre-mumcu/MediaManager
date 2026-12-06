using MediaManager.Domain.Common;

namespace MediaManager.Domain.Operations;

/// <summary>Yedeğin neden alındığı. Değerler veritabanında saklandığı için değiştirilmez.</summary>
public enum BackupKind
{
    Manual = 1,
    Scheduled = 2,
    PreMigration = 3,
    PreUpdate = 4,
    PreRestore = 5,
}

public enum BackupStatus
{
    /// <summary>Yedek yazıldı ama doğrulanamadı.</summary>
    Succeeded = 1,
    Failed = 2,

    /// <summary>Yedek yazıldı ve veritabanı <c>PRAGMA integrity_check</c> ile doğrulandı.</summary>
    Verified = 3,
}

/// <summary>Alınan bir yedeğin kaydı (P0 §14, Database-Design §3.7). Dosya silindiğinde (saklama politikası) kayıt da silinir.</summary>
public sealed class BackupRecord
{
    public const int MaxFilePathLength = 1024;
    public const int MaxErrorLength = 2000;

    private BackupRecord()
    {
        FilePath = string.Empty;
    }

    private BackupRecord(BackupKind kind, string filePath, DateTime createdAtUtc, Guid? createdByUserId)
    {
        if (string.IsNullOrWhiteSpace(filePath) || filePath.Length > MaxFilePathLength)
        {
            throw new DomainException($"Yedek yolu 1–{MaxFilePathLength} karakter olmalıdır.");
        }

        Id = Guid.CreateVersion7();
        Kind = kind;
        FilePath = filePath;
        CreatedAt = createdAtUtc;
        CreatedByUserId = createdByUserId;
    }

    public Guid Id { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public BackupKind Kind { get; private set; }

    public string FilePath { get; private set; }

    public long SizeBytes { get; private set; }

    public BackupStatus Status { get; private set; }

    public DateTime? VerifiedAt { get; private set; }

    public string? Error { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    /// <summary>Yedekte yedek parolasıyla şifrelenmiş taşınabilir anahtar kopyası var mı (Risks.md S8, T1).</summary>
    public bool HasPortableKey { get; private set; }

    public static BackupRecord Succeeded(
        BackupKind kind, string filePath, long sizeBytes, bool verified, bool hasPortableKey, DateTime createdAtUtc, Guid? createdByUserId) =>
        new(kind, filePath, createdAtUtc, createdByUserId)
        {
            SizeBytes = sizeBytes,
            Status = verified ? BackupStatus.Verified : BackupStatus.Succeeded,
            VerifiedAt = verified ? createdAtUtc : null,
            HasPortableKey = hasPortableKey,
        };

    public static BackupRecord Failed(BackupKind kind, string filePath, string error, DateTime createdAtUtc, Guid? createdByUserId) =>
        new(kind, filePath, createdAtUtc, createdByUserId)
        {
            Status = BackupStatus.Failed,
            Error = error.Length > MaxErrorLength ? error[..MaxErrorLength] : error,
        };
}
