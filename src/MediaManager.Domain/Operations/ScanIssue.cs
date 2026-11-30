namespace MediaManager.Domain.Operations;

/// <summary>Tarama sorununun önemi. Değerler veritabanında saklandığı için değiştirilmez.</summary>
public enum ScanIssueSeverity
{
    Info = 1,
    Warning = 2,
    Error = 3,
}

/// <summary>Tarama sorununun türü (arayüz dile bağımsız koddan metin üretir). Değerler değiştirilmez.</summary>
public enum ScanIssueCode
{
    /// <summary>Klasör var ama okunamıyor.</summary>
    AccessDenied = 1,

    /// <summary>Dosya yolu güvensiz veya geçersiz (<c>..</c>, çok uzun); dosya kaydedilmedi.</summary>
    InvalidPath = 2,

    /// <summary>Aynı film, sürüm etiketi olmadan birden fazla kez bulundu.</summary>
    Duplicate = 3,

    /// <summary>Ekstra bulundu ama ait olduğu içerik bulunamadı; eşleşmemiş içerik olarak eklendi.</summary>
    ExtraWithoutOwner = 4,

    /// <summary>Altyazının ait olduğu video bulunamadı.</summary>
    OrphanSubtitle = 5,

    /// <summary>Parmak izi hesaplanamadı (dosya okunamadı); taşınma tespiti bu dosya için çalışmaz.</summary>
    Unreadable = 6,
}

/// <summary>
/// Tarama sırasında karşılaşılan sorun (Database-Design §3.7, P0 §6 "tarama hatalarını raporlama"). Her tarama, taradığı
/// klasörlerin önceki sorunlarını silip güncel durumu yazar.
/// </summary>
public sealed class ScanIssue
{
    public const int MaxRelativePathLength = 1024;
    public const int MaxDetailLength = 500;

    private ScanIssue()
    {
    }

    public ScanIssue(Guid? jobId, Guid libraryFolderId, string? relativePath, ScanIssueSeverity severity, ScanIssueCode code, string? detail, DateTime nowUtc)
    {
        Id = Guid.CreateVersion7();
        JobId = jobId;
        LibraryFolderId = libraryFolderId;
        RelativePath = relativePath is { Length: > MaxRelativePathLength } ? relativePath[..MaxRelativePathLength] : relativePath;
        Severity = severity;
        Code = code;
        Detail = detail is { Length: > MaxDetailLength } ? detail[..MaxDetailLength] : detail;
        CreatedAt = nowUtc;
    }

    public Guid Id { get; private set; }

    /// <summary>Sorunu bulan tarama işi; doğrudan çağrılan taramalarda boş.</summary>
    public Guid? JobId { get; private set; }

    public Guid LibraryFolderId { get; private set; }

    /// <summary>Klasöre göreli yol; klasörün tamamıyla ilgili sorunlarda boş.</summary>
    public string? RelativePath { get; private set; }

    public ScanIssueSeverity Severity { get; private set; }

    public ScanIssueCode Code { get; private set; }

    /// <summary>Teknik ayrıntı (ör. istisna mesajı); arayüzde olduğu gibi gösterilir.</summary>
    public string? Detail { get; private set; }

    public DateTime CreatedAt { get; private set; }
}
