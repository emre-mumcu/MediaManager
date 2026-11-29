using MediaManager.Domain.Common;

namespace MediaManager.Domain.Libraries;

/// <summary>Medya kaynağı klasörünün erişilebilirlik durumu. Değerler veritabanında saklandığı için değiştirilmez.</summary>
public enum SourceStatus
{
    Unknown = 0,
    Online = 1,
    Offline = 2,
    AccessDenied = 3,
}

/// <summary>
/// Bir kütüphaneye ait fiziksel klasör (yerel disk, USB disk veya UNC ağ yolu).
/// Çevrimdışı bir klasörün içeriği silinmez; yalnızca durumu değişir (P0 §6).
/// </summary>
public sealed class LibraryFolder
{
    public const int MaxPathLength = 1024;
    public const int MaxStatusMessageLength = 500;

    private LibraryFolder()
    {
        Path = string.Empty;
    }

    internal LibraryFolder(Guid libraryId, string normalizedPath)
    {
        Id = Guid.CreateVersion7();
        LibraryId = libraryId;
        Path = normalizedPath;
        IsNetworkPath = normalizedPath.StartsWith(@"\\", StringComparison.Ordinal);
        Status = SourceStatus.Unknown;
    }

    public Guid Id { get; private set; }

    public Guid LibraryId { get; private set; }

    /// <summary>Mutlak, normalize edilmiş yol (sonda ayraç yok). Windows'ta büyük/küçük harf duyarsızdır.</summary>
    public string Path { get; private set; }

    public bool IsNetworkPath { get; private set; }

    public SourceStatus Status { get; private set; }

    public string? StatusMessage { get; private set; }

    public DateTime? LastCheckedAt { get; private set; }

    public DateTime? LastOnlineAt { get; private set; }

    public DateTime? LastScanAt { get; private set; }

    public void UpdateStatus(SourceStatus status, DateTime nowUtc, string? message = null)
    {
        Status = status;
        StatusMessage = message is { Length: > MaxStatusMessageLength } ? message[..MaxStatusMessageLength] : message;
        LastCheckedAt = nowUtc;
        if (status == SourceStatus.Online)
        {
            LastOnlineAt = nowUtc;
        }
    }

    public void MarkScanned(DateTime nowUtc) => LastScanAt = nowUtc;

    /// <summary>
    /// Klasöre göreli bir dosya yolunu mutlak yola çevirir (Architecture §6.4, Risks.md S3). Göreli yol önce
    /// <see cref="Media.MediaFile.ValidateRelativePath"/> ile doğrulanır, sonra birleştirilen yolun klasör kökünün
    /// altında kaldığı ayrıca kontrol edilir. İstemciden gelen yol hiçbir zaman buraya verilmez; yalnızca veritabanındaki yollar.
    /// </summary>
    /// <exception cref="DomainException">Yol güvenli değil.</exception>
    public string ResolveFullPath(string relativePath) => ResolveFullPath(Path, relativePath);

    /// <inheritdoc cref="ResolveFullPath(string)"/>
    /// <param name="folderPath">Veritabanındaki normalize edilmiş klasör yolu.</param>
    /// <param name="relativePath">Klasöre göreli dosya yolu.</param>
    public static string ResolveFullPath(string folderPath, string relativePath)
    {
        var validated = Media.MediaFile.ValidateRelativePath(relativePath);
        var full = System.IO.Path.GetFullPath(System.IO.Path.Join(folderPath, validated));

        return IsSameOrNested(folderPath, full) && !string.Equals(full, folderPath, StringComparison.OrdinalIgnoreCase)
            ? full
            : throw new DomainException($"Dosya yolu klasörün dışına çıkıyor: '{relativePath}'");
    }

    /// <summary>Yolu mutlak ve karşılaştırılabilir biçime getirir; göreli yolları reddeder.</summary>
    public static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !System.IO.Path.IsPathFullyQualified(path.Trim()))
        {
            throw new DomainException($"Klasör yolu mutlak olmalıdır (ör. D:\\Filmler veya \\\\NAS\\Filmler): '{path}'", DomainErrorCode.FolderPathNotAbsolute);
        }

        var full = System.IO.Path.GetFullPath(path.Trim());
        var normalized = System.IO.Path.TrimEndingDirectorySeparator(full);

        // Sürücü kökü ("D:\") ayraçsız bırakılırsa "D:" göreli yol anlamına gelir.
        if (normalized.Length == 2 && normalized[1] == ':')
        {
            normalized += System.IO.Path.DirectorySeparatorChar;
        }

        return normalized.Length <= MaxPathLength
            ? normalized
            : throw new DomainException($"Klasör yolu en fazla {MaxPathLength} karakter olabilir.", DomainErrorCode.FolderPathTooLong);
    }

    /// <summary><paramref name="candidate"/>, <paramref name="root"/> ile aynı mı veya onun alt klasörü mü?</summary>
    public static bool IsSameOrNested(string root, string candidate)
    {
        if (string.Equals(root, candidate, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var separator = System.IO.Path.DirectorySeparatorChar.ToString();
        var prefix = root.EndsWith(separator, StringComparison.Ordinal) ? root : root + separator;
        return candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
}
