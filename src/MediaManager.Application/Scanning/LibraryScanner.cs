using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
using MediaManager.Application.Scanning.Naming;
using MediaManager.Domain.Common;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Application.Scanning;

/// <summary>Bir taramanın özeti.</summary>
public sealed record ScanSummary(int FilesSeen, int Added, int Changed, int Skipped, int OfflineFolders);

/// <summary>
/// Kütüphane klasörlerini tarar ve veritabanıyla karşılaştırır (Architecture §6.3, Phase 3 kapsamı):
/// yeni video dosyaları için öğe oluşturur, değişen dosyaları yeniden analiz için işaretler.
/// Çevrimdışı klasörlerin içeriğine dokunmaz. Kayıp dosya ve taşınma tespiti Phase 6'da (İB 6.3) gelir.
/// </summary>
public sealed class LibraryScanner(
    IMediaDbContext db,
    IMediaFileSystem fileSystem,
    IDbWriteGate writeGate,
    TimeProvider timeProvider,
    ILogger<LibraryScanner> logger)
{
    /// <summary>Bir transaction'da kaydedilen en fazla yeni/değişen kayıt (ADR-0017).</summary>
    internal const int BatchSize = 500;

    public async Task<ScanSummary> ScanAsync(Guid libraryId, IJobProgress progress, CancellationToken cancellationToken)
    {
        var library = await db.MediaLibraries.Include(l => l.Folders).SingleOrDefaultAsync(l => l.Id == libraryId, cancellationToken)
            ?? throw new InvalidOperationException("Kütüphane bulunamadı.");

        if (library.Kind is not (LibraryKind.Movies or LibraryKind.Videos))
        {
            throw new InvalidOperationException($"{library.Kind} türündeki kütüphanelerin taranması henüz desteklenmiyor.");
        }

        int seen = 0, added = 0, changed = 0, skipped = 0, offline = 0, pending = 0;

        foreach (var folder in library.Folders)
        {
            var now = timeProvider.GetUtcNow().UtcDateTime;
            if (!fileSystem.DirectoryExists(folder.Path))
            {
                // Çevrimdışı kaynak içeriğin silindiği anlamına gelmez (P0 §6).
                folder.UpdateStatus(SourceStatus.Offline, now, "Klasöre erişilemiyor.");
                offline++;
                logger.LogWarning("Klasör çevrimdışı, atlandı: {Folder}", folder.Path);
                continue;
            }

            folder.UpdateStatus(SourceStatus.Online, now);

            var existing = await db.MediaFiles
                .Where(file => file.LibraryFolderId == folder.Id)
                .ToDictionaryAsync(file => file.RelativePath, StringComparer.OrdinalIgnoreCase, cancellationToken);

            foreach (var entry in fileSystem.EnumerateFiles(folder.Path, cancellationToken))
            {
                var parsed = MediaPathParser.Parse(entry.RelativePath, library.Kind);
                if (parsed.Kind == MediaPathKind.Ignored)
                {
                    continue;
                }

                seen++;
                if (existing.TryGetValue(entry.RelativePath, out var file))
                {
                    if (file.UpdateFileInfo(entry.SizeBytes, entry.ModifiedAtUtc))
                    {
                        changed++;
                        pending++;
                    }
                }
                else if (TryCreateItem(library, folder, entry, parsed, now) is { } item)
                {
                    db.MediaItems.Add(item);
                    added++;
                    pending++;
                }
                else
                {
                    skipped++;
                }

                if (pending >= BatchSize)
                {
                    await SaveBatchAsync(cancellationToken);
                    pending = 0;
                    progress.Report(0, JobMessage.Of(JobMessageKind.ScanProgress, seen, added));
                }
            }

            folder.MarkScanned(timeProvider.GetUtcNow().UtcDateTime);
        }

        library.MarkScanned(timeProvider.GetUtcNow().UtcDateTime);
        await SaveBatchAsync(cancellationToken);

        var summary = new ScanSummary(seen, added, changed, skipped, offline);
        logger.LogInformation("Kütüphane tarandı: {Library} {@Summary}", library.Name, summary);
        return summary;
    }

    /// <summary>
    /// Yeni dosya için öğe. Ekstralar (fragman, kamera arkası …) ayrı film olarak eklenmez; ait oldukları içeriğe bağlanmaları
    /// ExtraType alanıyla birlikte İB 6.3'te gelir. Dizi bölümleri TV kütüphanesi taramasıyla (İB 6.3–6.4) gelir.
    /// </summary>
    private MediaItem? TryCreateItem(MediaLibrary library, LibraryFolder folder, FileEntry entry, ParsedMediaPath parsed, DateTime now)
    {
        if (parsed.Kind is MediaPathKind.Extra or MediaPathKind.Episode)
        {
            return null;
        }

        try
        {
            MediaItem item = parsed.Kind == MediaPathKind.Movie
                ? new Movie(library.Id, parsed.Title, parsed.Year, now)
                : new Video(library.Id, parsed.Title, now);
            item.AddFile(folder.Id, entry.RelativePath, entry.SizeBytes, entry.ModifiedAtUtc);
            return item;
        }
        catch (DomainException exception)
        {
            // Ayrıntılı tarama sorunları (ScanIssue) Phase 6'da kaydedilir.
            logger.LogWarning("Dosya atlandı: {Folder} / {RelativePath}: {Reason}", folder.Path, entry.RelativePath, exception.Message);
            return null;
        }
    }

    private async Task SaveBatchAsync(CancellationToken cancellationToken)
    {
        await using (await writeGate.AcquireAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
