using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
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
        _ => LibraryError.Invalid,
    });
}

public sealed record FolderSummary(Guid Id, string Path, SourceStatus Status, DateTime? LastScanAt);

/// <summary>Son iş özeti. <c>Message</c> dile bağımsızdır (ADR-0031); <c>Error</c> teknik hata özetidir.</summary>
public sealed record JobSummary(JobKind Kind, JobStatus Status, double Progress, JobMessage? Message, string? Error, DateTime CreatedAt);

public sealed record LibrarySummary(
    Guid Id,
    string Name,
    LibraryKind Kind,
    int ItemCount,
    DateTime? LastScanAt,
    IReadOnlyList<FolderSummary> Folders);

public sealed record LibraryDetails(LibrarySummary Library, IReadOnlyList<JobSummary> RecentJobs);

/// <summary>Gezinme menüsündeki kütüphane bağlantısı (ad ve türe göre ikon).</summary>
public sealed record LibraryLink(Guid Id, string Name, LibraryKind Kind);

/// <summary>
/// Kütüphane yönetimi kullanım senaryoları (P0 §6). Phase 3'te yalnızca Movies ve Videos türleri taranabilir.
/// Klasör eklenince tarama otomatik kuyruğa alınır. Yetkilendirme Phase 5'te eklenir.
/// </summary>
public sealed class LibraryService(IMediaDbContext db, IMediaFileSystem fileSystem, IJobQueue jobQueue, TimeProvider timeProvider)
{
    public static readonly IReadOnlyList<LibraryKind> SupportedKinds = [LibraryKind.Movies, LibraryKind.Videos];

    /// <summary>Kabuktaki menü için kütüphaneler; her sayfada çağrıldığı için klasör ve sayım yüklemez.</summary>
    public async Task<IReadOnlyList<LibraryLink>> ListLinksAsync(CancellationToken cancellationToken) =>
        await db.MediaLibraries.AsNoTracking()
            .OrderBy(l => l.SortOrder).ThenBy(l => l.Name)
            .Select(l => new LibraryLink(l.Id, l.Name, l.Kind))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<LibrarySummary>> ListAsync(CancellationToken cancellationToken)
    {
        var libraries = await db.MediaLibraries.AsNoTracking().Include(l => l.Folders)
            .OrderBy(l => l.SortOrder).ThenBy(l => l.Name)
            .ToListAsync(cancellationToken);
        var counts = await db.MediaItems.GroupBy(i => i.LibraryId)
            .Select(g => new { LibraryId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.LibraryId, x => x.Count, cancellationToken);

        return libraries.Select(l => ToSummary(l, counts.GetValueOrDefault(l.Id))).ToList();
    }

    public async Task<LibraryDetails?> GetAsync(Guid libraryId, CancellationToken cancellationToken)
    {
        var library = await db.MediaLibraries.AsNoTracking().Include(l => l.Folders)
            .SingleOrDefaultAsync(l => l.Id == libraryId, cancellationToken);
        if (library is null)
        {
            return null;
        }

        var count = await db.MediaItems.CountAsync(i => i.LibraryId == libraryId, cancellationToken);
        var jobs = await db.BackgroundJobs.AsNoTracking()
            .Where(j => j.TargetId == libraryId)
            .OrderByDescending(j => j.CreatedAt)
            .Take(5)
            .Select(j => new { j.Kind, j.Status, j.Progress, j.ProgressText, j.Error, j.CreatedAt })
            .ToListAsync(cancellationToken);

        return new LibraryDetails(
            ToSummary(library, count),
            jobs.Select(j => new JobSummary(j.Kind, j.Status, j.Progress, JobMessage.Parse(j.ProgressText), j.Error, j.CreatedAt)).ToList());
    }

    public async Task<OperationResult> CreateAsync(string name, LibraryKind kind, string folderPath, CancellationToken cancellationToken)
    {
        if (!SupportedKinds.Contains(kind))
        {
            return OperationResult.Fail(LibraryError.UnsupportedKind);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        MediaLibrary library;
        try
        {
            library = MediaLibrary.Create(name, kind, now);
            var folder = library.AddFolder(folderPath, now);
            UpdateFolderStatus(folder, now);
        }
        catch (DomainException exception)
        {
            return OperationResult.Fail(exception);
        }

        if (await db.MediaLibraries.AnyAsync(l => l.NormalizedName == library.NormalizedName, cancellationToken))
        {
            return OperationResult.Fail(LibraryError.NameTaken);
        }

        db.MediaLibraries.Add(library);
        await db.SaveChangesAsync(cancellationToken);
        await StartScanAsync(library.Id, cancellationToken);
        return OperationResult.Ok(library.Id);
    }

    public async Task<OperationResult> AddFolderAsync(Guid libraryId, string folderPath, CancellationToken cancellationToken)
    {
        var library = await db.MediaLibraries.Include(l => l.Folders).SingleOrDefaultAsync(l => l.Id == libraryId, cancellationToken);
        if (library is null)
        {
            return OperationResult.Fail(LibraryError.LibraryNotFound);
        }

        try
        {
            var now = timeProvider.GetUtcNow().UtcDateTime;
            UpdateFolderStatus(library.AddFolder(folderPath, now), now);
        }
        catch (DomainException exception)
        {
            return OperationResult.Fail(exception);
        }

        await db.SaveChangesAsync(cancellationToken);
        await StartScanAsync(libraryId, cancellationToken);
        return OperationResult.Ok(libraryId);
    }

    public Task<Guid> StartScanAsync(Guid libraryId, CancellationToken cancellationToken) =>
        jobQueue.EnqueueAsync(JobKind.LibraryScan, JobPriority.High, libraryId, requestedByUserId: null, cancellationToken);

    private void UpdateFolderStatus(LibraryFolder folder, DateTime now) =>
        folder.UpdateStatus(
            fileSystem.DirectoryExists(folder.Path) ? SourceStatus.Online : SourceStatus.Offline,
            now,
            fileSystem.DirectoryExists(folder.Path) ? null : "Klasöre şu anda erişilemiyor.");

    private static LibrarySummary ToSummary(MediaLibrary library, int itemCount) =>
        new(
            library.Id,
            library.Name,
            library.Kind,
            itemCount,
            library.LastScanAt,
            library.Folders.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .Select(f => new FolderSummary(f.Id, f.Path, f.Status, f.LastScanAt))
                .ToList());
}
