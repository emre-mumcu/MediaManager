using MediaManager.Domain.Common;

namespace MediaManager.Domain.Libraries;

/// <summary>Kütüphane türü. Değerler veritabanında saklandığı için değiştirilmez.</summary>
public enum LibraryKind
{
    Movies = 1,
    TvShows = 2,
    Videos = 3,
    Photos = 4,
}

/// <summary>
/// Bir veya daha fazla klasörden oluşan medya kütüphanesi (P0 §6, Database-Design §3.2).
/// Klasör kuralları burada zorlanır: aynı klasör iki kez eklenemez, klasörler iç içe olamaz.
/// Kütüphane silmek diskteki dosyalara asla dokunmaz (CLAUDE.md §5).
/// </summary>
public sealed class MediaLibrary
{
    public const int MaxNameLength = 100;
    public const int DefaultScanIntervalMinutes = 360;

    private readonly List<LibraryFolder> _folders = [];

    private MediaLibrary()
    {
        Name = string.Empty;
        NormalizedName = string.Empty;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    /// <summary>Benzersizlik anahtarı (<see cref="TextFolding"/>).</summary>
    public string NormalizedName { get; private set; }

    public LibraryKind Kind { get; private set; }

    public int ScanIntervalMinutes { get; private set; }

    public bool WatchForChanges { get; private set; }

    public int SortOrder { get; private set; }

    /// <summary>Öğelerin kendi yaş sınırı yoksa geçerli olan varsayılan (ebeveyn kontrolü).</summary>
    public Guid? DefaultContentRatingId { get; private set; }

    public void SetDefaultContentRating(Guid? contentRatingId) => DefaultContentRatingId = contentRatingId;

    public bool IsEnabled { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    public DateTime? LastScanAt { get; private set; }

    /// <summary>Optimistic concurrency token.</summary>
    public int Version { get; private set; }

    public IReadOnlyCollection<LibraryFolder> Folders => _folders;

    public static MediaLibrary Create(string name, LibraryKind kind, DateTime nowUtc)
    {
        var library = new MediaLibrary
        {
            Id = Guid.CreateVersion7(),
            Kind = kind,
            ScanIntervalMinutes = DefaultScanIntervalMinutes,
            WatchForChanges = true,
            IsEnabled = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };
        library.SetName(name);
        return library;
    }

    public void Rename(string name, DateTime nowUtc)
    {
        SetName(name);
        Touch(nowUtc);
    }

    /// <summary>Klasör ekler. Yol mutlak olmalı; aynı veya iç içe bir klasör zaten varsa reddedilir.</summary>
    public LibraryFolder AddFolder(string path, DateTime nowUtc)
    {
        var normalized = LibraryFolder.NormalizePath(path);

        foreach (var existing in _folders)
        {
            if (string.Equals(existing.Path, normalized, StringComparison.OrdinalIgnoreCase))
            {
                throw new DomainException($"Klasör bu kütüphanede zaten var: {normalized}", DomainErrorCode.FolderAlreadyInLibrary);
            }

            if (LibraryFolder.IsSameOrNested(existing.Path, normalized) || LibraryFolder.IsSameOrNested(normalized, existing.Path))
            {
                throw new DomainException($"Klasörler iç içe olamaz: '{existing.Path}' ve '{normalized}'.", DomainErrorCode.FoldersNested);
            }
        }

        var folder = new LibraryFolder(Id, normalized);
        _folders.Add(folder);
        Touch(nowUtc);
        return folder;
    }

    /// <summary>Klasörü kütüphaneden çıkarır. Diskteki dosyalara dokunulmaz.</summary>
    public void RemoveFolder(Guid folderId, DateTime nowUtc)
    {
        var folder = _folders.SingleOrDefault(f => f.Id == folderId)
            ?? throw new DomainException($"Klasör bu kütüphaneye ait değil: {folderId}");
        _folders.Remove(folder);
        Touch(nowUtc);
    }

    public void MarkScanned(DateTime nowUtc) => LastScanAt = nowUtc;

    private void SetName(string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxNameLength)
        {
            throw new DomainException($"Kütüphane adı 1–{MaxNameLength} karakter olmalıdır.", DomainErrorCode.LibraryNameInvalid);
        }

        Name = trimmed;
        NormalizedName = TextFolding.Fold(trimmed);
    }

    private void Touch(DateTime nowUtc)
    {
        UpdatedAt = nowUtc;
        Version++;
    }
}
