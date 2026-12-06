using MediaManager.Application.Abstractions;
using MediaManager.Application.Security;
using MediaManager.Domain.Common;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Playback;

public enum StreamLookupStatus
{
    Found,
    NotFound,

    /// <summary>Dosyanın bulunduğu kaynak (disk, USB, ağ) şu anda bağlı değil.</summary>
    SourceOffline,
}

/// <summary>Doğrudan akışla (Direct Play) sunulacak dosya.</summary>
public sealed record StreamableFile(string FullPath, string ContentType, long Length, DateTime LastModifiedUtc);

/// <summary>
/// Direct Play için dosyayı çözümler (Architecture §6.7). Yol yalnızca veritabanından gelir, klasör dışına çıkmadığı
/// doğrulanır; dosya artık bir reparse point ise sunulmaz (Risks.md S3). Oynatma kararı servisi Phase 7'de gelir.
/// Dosyanın öğesi kullanıcıya görünmüyorsa (kütüphane erişimi, ebeveyn kontrolü; ADR-0015) dosya "yok" sayılır.
/// </summary>
public sealed class StreamableFiles(IMediaDbContext db, IMediaFileSystem fileSystem, MediaAccess access)
{
    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mp4"] = "video/mp4",
        [".m4v"] = "video/mp4",
        [".webm"] = "video/webm",
        [".mkv"] = "video/x-matroska",
        [".mov"] = "video/quicktime",
        [".ts"] = "video/mp2t",
        [".m2ts"] = "video/mp2t",
        [".avi"] = "video/x-msvideo",
        [".ogv"] = "video/ogg",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".jpe"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif",
    };

    public async Task<(StreamLookupStatus Status, StreamableFile? File)> ResolveAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        var row = await (
                from file in db.MediaFiles.AsNoTracking()
                join folder in db.LibraryFolders.AsNoTracking() on file.LibraryFolderId equals folder.Id
                join item in items on file.MediaItemId equals item.Id
                where file.Id == fileId
                select new { file.RelativePath, file.State, FolderPath = folder.Path, folder.Status })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null || row.State != MediaFileState.Present)
        {
            return (StreamLookupStatus.NotFound, null);
        }

        if (row.Status == SourceStatus.Offline || !fileSystem.DirectoryExists(row.FolderPath))
        {
            return (StreamLookupStatus.SourceOffline, null);
        }

        string fullPath;
        try
        {
            fullPath = LibraryFolder.ResolveFullPath(row.FolderPath, row.RelativePath);
        }
        catch (DomainException)
        {
            return (StreamLookupStatus.NotFound, null);
        }

        var entry = fileSystem.GetFile(row.FolderPath, row.RelativePath);
        if (entry is null)
        {
            return (StreamLookupStatus.NotFound, null);
        }

        var contentType = ContentTypes.GetValueOrDefault(Path.GetExtension(fullPath), "application/octet-stream");
        return (StreamLookupStatus.Found, new StreamableFile(fullPath, contentType, entry.SizeBytes, entry.ModifiedAtUtc));
    }
}
