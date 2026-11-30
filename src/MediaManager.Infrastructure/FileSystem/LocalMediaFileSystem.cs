using MediaManager.Application.Abstractions;
using MediaManager.Domain.Libraries;

namespace MediaManager.Infrastructure.FileSystem;

/// <summary>
/// Yerel disk, USB disk ve UNC yolları için salt okunur dosya listeleme (P0 §6).
/// Junction ve sembolik bağlantılar (reparse point) izlenmez; böylece medya klasöründeki bir bağlantı
/// klasör dışına (ör. <c>C:\Windows</c>) çıkamaz (Risks.md S3). OneDrive "yalnızca bulutta" dosyaları da
/// reparse point olduğu için listelenmez.
/// </summary>
internal sealed class LocalMediaFileSystem : IMediaFileSystem
{
    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false,
    };

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public SourceStatus ProbeFolder(string path)
    {
        try
        {
            if (!Directory.Exists(path))
            {
                return SourceStatus.Offline;
            }

            // Var olan ama okuma izni olmayan klasör ilk girdide UnauthorizedAccessException fırlatır.
            using var entries = Directory.EnumerateFileSystemEntries(path).GetEnumerator();
            entries.MoveNext();
            return SourceStatus.Online;
        }
        catch (UnauthorizedAccessException)
        {
            return SourceStatus.AccessDenied;
        }
        catch (IOException)
        {
            return SourceStatus.Offline;
        }
    }

    public bool IsMappedNetworkDrive(string path)
    {
        var root = Path.GetPathRoot(path);
        if (root is not { Length: >= 2 } || root[1] != ':')
        {
            return false;
        }

        try
        {
            return new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public FileEntry? GetFile(string root, string relativePath)
    {
        var file = new FileInfo(Path.Join(root, relativePath));
        return file.Exists && (file.Attributes & Options.AttributesToSkip) == 0
            ? new FileEntry(relativePath, file.Length, file.LastWriteTimeUtc)
            : null;
    }

    public IEnumerable<FileEntry> EnumerateFiles(string root, CancellationToken cancellationToken)
    {
        foreach (var file in new DirectoryInfo(root).EnumerateFiles("*", Options))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return new FileEntry(Path.GetRelativePath(root, file.FullName), file.Length, file.LastWriteTimeUtc);
        }
    }
}
