using MediaManager.Application.Abstractions;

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

    public IEnumerable<FileEntry> EnumerateFiles(string root, CancellationToken cancellationToken)
    {
        foreach (var file in new DirectoryInfo(root).EnumerateFiles("*", Options))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return new FileEntry(Path.GetRelativePath(root, file.FullName), file.Length, file.LastWriteTimeUtc);
        }
    }
}
