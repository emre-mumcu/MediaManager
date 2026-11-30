namespace MediaManager.Domain.Common;

/// <summary>Kullanıcı girdisinden kaynaklanan iş kuralı ihlalleri (ADR-0031). Değerler arayüzde kaynak anahtarına eşlenir.</summary>
public enum DomainErrorCode
{
    /// <summary>İç tutarlılık hatası; kullanıcıya genel bir mesaj gösterilir.</summary>
    Unspecified = 0,
    LibraryNameInvalid,
    FolderPathNotAbsolute,
    FolderPathTooLong,
    FolderAlreadyInLibrary,
    FoldersNested,

    /// <summary>Tarama aralığı 0 (kapalı) veya izin verilen aralıkta olmalı.</summary>
    ScanIntervalInvalid,
}
