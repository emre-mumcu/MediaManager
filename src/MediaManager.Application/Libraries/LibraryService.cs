using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Application.Jobs;
using MediaManager.Application.Media;
using MediaManager.Application.Security;
using MediaManager.Domain.Common;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Libraries;

/// <summary>Kütüphane işleminin hatası; arayüz kendi dilinde gösterir (ADR-0031).</summary>
public enum LibraryError
{
    /// <summary>Beklenmeyen iş kuralı ihlali; genel mesaj gösterilir, ayrıntı logdadır.</summary>
    Invalid,
    UnsupportedKind,
    NameInvalid,
    NameTaken,
    FolderPathNotAbsolute,
    FolderPathTooLong,
    FolderAlreadyInLibrary,
    FoldersNested,
    LibraryNotFound,

    /// <summary>Bu işlem yalnızca yöneticilere açık.</summary>
    Forbidden,

    /// <summary>Eşlenmiş ağ sürücüsü (Z:\) servis olarak çalışırken görünmez; UNC yolu kullanılmalı (P0 §6).</summary>
    MappedNetworkDrive,

    FolderNotFound,

    /// <summary>Tarama aralığı 0 (kapalı) veya izin verilen aralıkta olmalı.</summary>
    ScanIntervalInvalid,
}

/// <summary>Bir işlemin sonucu; başarısızsa hata kodu.</summary>
public sealed record OperationResult(bool Succeeded, LibraryError? Error, Guid? Id = null)
{
    public static OperationResult Ok(Guid id) => new(true, null, id);

    public static OperationResult Fail(LibraryError error) => new(false, error);

    /// <summary>Domain kuralı ihlalini kullanıcıya yansıyan hata koduna çevirir.</summary>
    public static OperationResult Fail(DomainException exception) => Fail(exception.Code switch
    {
        DomainErrorCode.LibraryNameInvalid => LibraryError.NameInvalid,
        DomainErrorCode.FolderPathNotAbsolute => LibraryError.FolderPathNotAbsolute,
        DomainErrorCode.FolderPathTooLong => LibraryError.FolderPathTooLong,
        DomainErrorCode.FolderAlreadyInLibrary => LibraryError.FolderAlreadyInLibrary,
        DomainErrorCode.FoldersNested => LibraryError.FoldersNested,
        DomainErrorCode.ScanIntervalInvalid => LibraryError.ScanIntervalInvalid,
        _ => LibraryError.Invalid,
    });
}

public sealed record FolderSummary(Guid Id, string Path, SourceStatus Status, DateTime? LastScanAt, DateTime? LastCheckedAt);

/// <summary>Son iş özeti. <c>Message</c> dile bağımsızdır (ADR-0031); <c>Error</c> teknik hata özetidir.</summary>
public sealed record JobSummary(JobKind Kind, JobStatus Status, double Progress, JobMessage? Message, string? Error, DateTime CreatedAt);

/// <summary>Kütüphane özeti. <c>ScanIntervalMinutes</c> 0 ise zamanlanmış tarama kapalıdır.</summary>
public sealed record LibrarySummary(
    Guid Id,
    string Name,
    LibraryKind Kind,
    int ItemCount,
    DateTime? LastScanAt,
    IReadOnlyList<FolderSummary> Folders,
    int ScanIntervalMinutes = MediaLibrary.DefaultScanIntervalMinutes,
    bool WatchForChanges = true);

/// <summary>Tarama sorunu (yöneticilere). <c>FolderPath</c> sunucu yoludur; yalnızca yöneticilere gösterilir.</summary>
public sealed record ScanIssueSummary(
    string FolderPath, string? RelativePath, ScanIssueSeverity Severity, ScanIssueCode Code, string? Detail, DateTime CreatedAt);

/// <summary>
/// Kütüphane ayrıntısı. <c>CanManage</c> yanlışsa klasörler, işler ve tarama sorunları boş gelir (sunucu yolları yalnızca
/// yöneticilere). <c>Issues</c> en önemliden başlayarak en fazla <see cref="LibraryService.MaxListedIssues"/> sorundur;
/// <c>IssueCount</c> toplamdır.
/// </summary>
public sealed record LibraryDetails(
    LibrarySummary Library,
    IReadOnlyList<JobSummary> RecentJobs,
    bool CanManage,
    IReadOnlyList<ScanIssueSummary>? Issues = null,
    int IssueCount = 0,
    Guid? DefaultContentRatingId = null);

/// <summary>Gezinme menüsündeki kütüphane bağlantısı (ad ve türe göre ikon).</summary>
public sealed record LibraryLink(Guid Id, string Name, LibraryKind Kind);

/// <summary>
/// Kütüphane yönetimi kullanım senaryoları (P0 §6). Phase 3'te yalnızca Movies ve Videos türleri taranabilir.
/// Klasör eklenince tarama otomatik kuyruğa alınır. Kullanıcı yalnızca erişebildiği kütüphaneleri görür; oluşturma, ad değiştirme,
/// klasör ekleme ve çıkarma, silme, tarama ve iş geçmişi yalnızca yöneticilere açıktır (ADR-0015). Hiçbir işlem diskteki
/// dosyalara dokunmaz.
/// </summary>
public sealed class LibraryService(
    IMediaDbContext db, IMediaFileSystem fileSystem, IJobQueue jobQueue, TimeProvider timeProvider, MediaAccess access, ICurrentUser? currentUser = null)
{
    public static readonly IReadOnlyList<LibraryKind> SupportedKinds = [LibraryKind.Movies, LibraryKind.TvShows, LibraryKind.Videos, LibraryKind.Photos];

    /// <summary>Kütüphane sayfasında listelenen en fazla tarama sorunu.</summary>
    public const int MaxListedIssues = 200;

    /// <summary>Kabuktaki menü için kütüphaneler; her sayfada çağrıldığı için klasör ve sayım yüklemez.</summary>
    public async Task<IReadOnlyList<LibraryLink>> ListLinksAsync(CancellationToken cancellationToken) =>
        await (await access.LibrariesAsync(cancellationToken))
            .OrderBy(l => l.SortOrder).ThenBy(l => l.Name)
            .Select(l => new LibraryLink(l.Id, l.Name, l.Kind))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<LibrarySummary>> ListAsync(CancellationToken cancellationToken)
    {
        var canManage = await CanManageAsync(cancellationToken);
        var libraries = await (await access.LibrariesAsync(cancellationToken)).Include(l => l.Folders)
            .OrderBy(l => l.SortOrder).ThenBy(l => l.Name)
            .ToListAsync(cancellationToken);
        var counts = await (await access.ItemsAsync(cancellationToken)).Where(i => i.ParentId == null).GroupBy(i => i.LibraryId)
            .Select(g => new { LibraryId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.LibraryId, x => x.Count, cancellationToken);

        return libraries.Select(l => ToSummary(l, counts.GetValueOrDefault(l.Id), canManage)).ToList();
    }

    public async Task<LibraryDetails?> GetAsync(Guid libraryId, CancellationToken cancellationToken)
    {
        var library = await (await access.LibrariesAsync(cancellationToken)).Include(l => l.Folders)
            .SingleOrDefaultAsync(l => l.Id == libraryId, cancellationToken);
        if (library is null)
        {
            return null;
        }

        var count = await (await access.ItemsAsync(cancellationToken)).CountAsync(i => i.LibraryId == libraryId && i.ParentId == null, cancellationToken);
        var canManage = await CanManageAsync(cancellationToken);
        var jobs = !canManage ? [] : await db.BackgroundJobs.AsNoTracking()
            .Where(j => j.TargetId == libraryId)
            .OrderByDescending(j => j.CreatedAt)
            .Take(5)
            .Select(j => new { j.Kind, j.Status, j.Progress, j.ProgressText, j.Error, j.CreatedAt })
            .ToListAsync(cancellationToken);

        var issueCount = 0;
        IReadOnlyList<ScanIssueSummary> listed = [];
        if (canManage)
        {
            var issues =
                from issue in db.ScanIssues.AsNoTracking()
                join folder in db.LibraryFolders.AsNoTracking() on issue.LibraryFolderId equals folder.Id
                where folder.LibraryId == libraryId
                select new { Issue = issue, folder.Path };
            issueCount = await issues.CountAsync(cancellationToken);
            listed = await issues
                .OrderByDescending(x => x.Issue.Severity).ThenBy(x => x.Path).ThenBy(x => x.Issue.RelativePath)
                .Take(MaxListedIssues)
                .Select(x => new ScanIssueSummary(x.Path, x.Issue.RelativePath, x.Issue.Severity, x.Issue.Code, x.Issue.Detail, x.Issue.CreatedAt))
                .ToListAsync(cancellationToken);
        }

        return new LibraryDetails(
            ToSummary(library, count, canManage),
            jobs.Select(j => new JobSummary(j.Kind, j.Status, j.Progress, JobMessage.Parse(j.ProgressText), j.Error, j.CreatedAt)).ToList(),
            canManage,
            listed,
            issueCount,
            library.DefaultContentRatingId);
    }

    public async Task<OperationResult> CreateAsync(string name, LibraryKind kind, string folderPath, CancellationToken cancellationToken)
    {
        if (!await CanManageAsync(cancellationToken))
        {
            return OperationResult.Fail(LibraryError.Forbidden);
        }

        if (!SupportedKinds.Contains(kind))
        {
            return OperationResult.Fail(LibraryError.UnsupportedKind);
        }

        if (fileSystem.IsMappedNetworkDrive(folderPath))
        {
            return OperationResult.Fail(LibraryError.MappedNetworkDrive);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        MediaLibrary library;
        LibraryFolder folder;
        try
        {
            library = MediaLibrary.Create(name, kind, now);
            folder = library.AddFolder(folderPath, now);
        }
        catch (DomainException exception)
        {
            return OperationResult.Fail(exception);
        }

        if (await db.MediaLibraries.AnyAsync(l => l.NormalizedName == library.NormalizedName, cancellationToken))
        {
            return OperationResult.Fail(LibraryError.NameTaken);
        }

        await UpdateFolderStatusAsync(folder, now, cancellationToken);
        db.MediaLibraries.Add(library);
        await db.SaveChangesAsync(cancellationToken);
        await StartScanAsync(library.Id, cancellationToken);
        return OperationResult.Ok(library.Id);
    }

    public async Task<OperationResult> AddFolderAsync(Guid libraryId, string folderPath, CancellationToken cancellationToken)
    {
        if (!await CanManageAsync(cancellationToken))
        {
            return OperationResult.Fail(LibraryError.Forbidden);
        }

        if (fileSystem.IsMappedNetworkDrive(folderPath))
        {
            return OperationResult.Fail(LibraryError.MappedNetworkDrive);
        }

        var library = await db.MediaLibraries.Include(l => l.Folders).SingleOrDefaultAsync(l => l.Id == libraryId, cancellationToken);
        if (library is null)
        {
            return OperationResult.Fail(LibraryError.LibraryNotFound);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        LibraryFolder folder;
        try
        {
            folder = library.AddFolder(folderPath, now);
        }
        catch (DomainException exception)
        {
            return OperationResult.Fail(exception);
        }

        await UpdateFolderStatusAsync(folder, now, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await StartScanAsync(libraryId, cancellationToken);
        return OperationResult.Ok(libraryId);
    }

    /// <summary>Kütüphanenin adını değiştirir (yalnızca yöneticiler).</summary>
    public async Task<OperationResult> RenameAsync(Guid libraryId, string name, CancellationToken cancellationToken)
    {
        if (!await CanManageAsync(cancellationToken))
        {
            return OperationResult.Fail(LibraryError.Forbidden);
        }

        var library = await db.MediaLibraries.SingleOrDefaultAsync(l => l.Id == libraryId, cancellationToken);
        if (library is null)
        {
            return OperationResult.Fail(LibraryError.LibraryNotFound);
        }

        try
        {
            library.Rename(name, timeProvider.GetUtcNow().UtcDateTime);
        }
        catch (DomainException exception)
        {
            return OperationResult.Fail(exception);
        }

        if (await db.MediaLibraries.AnyAsync(l => l.Id != libraryId && l.NormalizedName == library.NormalizedName, cancellationToken))
        {
            return OperationResult.Fail(LibraryError.NameTaken);
        }

        await db.SaveChangesAsync(cancellationToken);
        return OperationResult.Ok(libraryId);
    }

    /// <summary>Tarama ayarları: zamanlanmış tarama aralığı (0 = kapalı) ve değişiklik izleme (yalnızca yöneticiler).</summary>
    public async Task<OperationResult> ConfigureScanningAsync(Guid libraryId, int scanIntervalMinutes, bool watchForChanges, CancellationToken cancellationToken)
    {
        if (!await CanManageAsync(cancellationToken))
        {
            return OperationResult.Fail(LibraryError.Forbidden);
        }

        var library = await db.MediaLibraries.SingleOrDefaultAsync(l => l.Id == libraryId, cancellationToken);
        if (library is null)
        {
            return OperationResult.Fail(LibraryError.LibraryNotFound);
        }

        try
        {
            library.ConfigureScanning(scanIntervalMinutes, watchForChanges, timeProvider.GetUtcNow().UtcDateTime);
        }
        catch (DomainException exception)
        {
            return OperationResult.Fail(exception);
        }

        await db.SaveChangesAsync(cancellationToken);
        return OperationResult.Ok(libraryId);
    }

    /// <summary>
    /// Kütüphanenin varsayılan yaş sınırı (İB 6.7, P0 ebeveyn kontrolü): kendi yaş sınırı olmayan öğeler için geçerlidir; <see langword="null"/>
    /// derecelendirmesiz demektir. Yalnızca yöneticiler.
    /// </summary>
    public async Task<OperationResult> SetDefaultContentRatingAsync(Guid libraryId, Guid? contentRatingId, CancellationToken cancellationToken)
    {
        if (!await CanManageAsync(cancellationToken))
        {
            return OperationResult.Fail(LibraryError.Forbidden);
        }

        var library = await db.MediaLibraries.SingleOrDefaultAsync(l => l.Id == libraryId, cancellationToken);
        if (library is null)
        {
            return OperationResult.Fail(LibraryError.LibraryNotFound);
        }

        if (contentRatingId is { } id && !await db.ContentRatings.AnyAsync(r => r.Id == id, cancellationToken))
        {
            return OperationResult.Fail(LibraryError.Invalid);
        }

        library.SetDefaultContentRating(contentRatingId);
        await db.SaveChangesAsync(cancellationToken);
        return OperationResult.Ok(libraryId);
    }

    /// <summary>
    /// Klasörü kütüphaneden çıkarır (P0 §6). Diskteki dosyalara dokunulmaz. Klasördeki dosya kayıtları silinir; başka klasörde
    /// dosyası kalmayan öğeler ve onlara bağlı izleme verisi aynı işlemde silinir (Database-Design §4). Sayfa yeniden kimlik
    /// doğrulama ister.
    /// </summary>
    public async Task<OperationResult> RemoveFolderAsync(Guid libraryId, Guid folderId, CancellationToken cancellationToken)
    {
        if (!await CanManageAsync(cancellationToken))
        {
            return OperationResult.Fail(LibraryError.Forbidden);
        }

        var library = await db.MediaLibraries.Include(l => l.Folders).SingleOrDefaultAsync(l => l.Id == libraryId, cancellationToken);
        if (library is null)
        {
            return OperationResult.Fail(LibraryError.LibraryNotFound);
        }

        var folder = library.Folders.SingleOrDefault(f => f.Id == folderId);
        if (folder is null)
        {
            return OperationResult.Fail(LibraryError.FolderNotFound);
        }

        var orphans = await db.MediaItems
            .Where(item => item.Files.Any(file => file.LibraryFolderId == folderId) && item.Files.All(file => file.LibraryFolderId == folderId))
            .ToListAsync(cancellationToken);
        db.MediaItems.RemoveRange(orphans);
        library.RemoveFolder(folderId, timeProvider.GetUtcNow().UtcDateTime);
        db.LibraryFolders.Remove(folder);
        Audit(AuditActions.LibraryFolderRemoved, libraryId, JsonSerializer.Serialize(new { library.Name, folder.Path }));
        await db.SaveChangesAsync(cancellationToken);

        // Bölümleri giden sezon ve diziler (Database-Design §4).
        if (await MediaHierarchy.RemoveEmptyContainersAsync(db, cancellationToken) > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        return OperationResult.Ok(libraryId);
    }

    /// <summary>
    /// Kütüphaneyi siler (P0 §6): klasörler, öğeler, dosya kayıtları, izleme verisi ve kütüphane erişimleri veritabanından
    /// silinir. Diskteki dosyalara asla dokunulmaz. Sayfa yeniden kimlik doğrulama ister.
    /// </summary>
    public async Task<OperationResult> DeleteAsync(Guid libraryId, CancellationToken cancellationToken)
    {
        if (!await CanManageAsync(cancellationToken))
        {
            return OperationResult.Fail(LibraryError.Forbidden);
        }

        var library = await db.MediaLibraries.Include(l => l.Folders).SingleOrDefaultAsync(l => l.Id == libraryId, cancellationToken);
        if (library is null)
        {
            return OperationResult.Fail(LibraryError.LibraryNotFound);
        }

        db.MediaItems.RemoveRange(await db.MediaItems.Where(item => item.LibraryId == libraryId).ToListAsync(cancellationToken));
        db.MediaLibraries.Remove(library);
        Audit(AuditActions.LibraryDeleted, libraryId, JsonSerializer.Serialize(new { library.Name, Folders = library.Folders.Select(f => f.Path) }));
        await db.SaveChangesAsync(cancellationToken);
        return OperationResult.Ok(libraryId);
    }

    private void Audit(string action, Guid libraryId, string details) =>
        db.AuditLog.Add(AuditEntry.Create(
            currentUser?.UserId is null ? AuditActor.System : AuditActor.User, action, timeProvider.GetUtcNow().UtcDateTime, currentUser?.UserId,
            "Library", libraryId.ToString(), detailsJson: details));

    /// <summary>Kütüphaneyi yeniden tarar (yalnızca yöneticiler).</summary>
    public async Task<OperationResult> ScanAsync(Guid libraryId, CancellationToken cancellationToken)
    {
        if (!await CanManageAsync(cancellationToken))
        {
            return OperationResult.Fail(LibraryError.Forbidden);
        }

        if (!await db.MediaLibraries.AnyAsync(l => l.Id == libraryId, cancellationToken))
        {
            return OperationResult.Fail(LibraryError.LibraryNotFound);
        }

        await StartScanAsync(libraryId, cancellationToken);
        return OperationResult.Ok(libraryId);
    }

    /// <summary>Geçerli kullanıcı kütüphaneleri yönetebilir mi (SuperAdmin, Admin).</summary>
    public async Task<bool> CanManageAsync(CancellationToken cancellationToken) =>
        (await access.GetContextAsync(cancellationToken)).CanManageLibraries;

    private Task<Guid> StartScanAsync(Guid libraryId, CancellationToken cancellationToken) =>
        jobQueue.EnqueueAsync(JobKind.LibraryScan, JobPriority.High, libraryId, requestedByUserId: null, cancellationToken);

    private async Task UpdateFolderStatusAsync(LibraryFolder folder, DateTime now, CancellationToken cancellationToken) =>
        folder.UpdateStatus(await SourceProbe.ProbeAsync(fileSystem, folder.Path, SourceProbe.DefaultTimeout, timeProvider, cancellationToken), now);

    private static LibrarySummary ToSummary(MediaLibrary library, int itemCount, bool includeFolders) =>
        new(
            library.Id,
            library.Name,
            library.Kind,
            itemCount,
            library.LastScanAt,
            !includeFolders ? [] : library.Folders.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .Select(f => new FolderSummary(f.Id, f.Path, f.Status, f.LastScanAt, f.LastCheckedAt))
                .ToList(),
            library.ScanIntervalMinutes,
            library.WatchForChanges);
}
