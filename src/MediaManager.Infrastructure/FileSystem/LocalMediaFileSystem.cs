using System.Buffers.Binary;
using System.IO.Hashing;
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
    /// <summary>Parmak izinde okunan baş ve son parça boyutu (ADR-0018).</summary>
    internal const int FingerprintChunkBytes = 1024 * 1024;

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

    public string? ComputeFingerprint(string root, string relativePath)
    {
        try
        {
            var file = new FileInfo(Path.Join(root, relativePath));
            if (!file.Exists || (file.Attributes & Options.AttributesToSkip) != 0)
            {
                return null;
            }

            // Başka bir uygulama dosyayı yazarken veya oynatırken de okunabilsin; dosya yalnızca okunur.
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 0);
            var length = stream.Length;
            var hash = new XxHash64();
            Span<byte> lengthBytes = stackalloc byte[sizeof(long)];
            BinaryPrimitives.WriteInt64LittleEndian(lengthBytes, length);
            hash.Append(lengthBytes);

            var buffer = new byte[FingerprintChunkBytes];
            AppendChunk(stream, 0, (int)Math.Min(length, FingerprintChunkBytes), buffer, hash);
            if (length > FingerprintChunkBytes)
            {
                // Küçük dosyalarda son parça ilk parçayla örtüşmez; yalnızca kalan kısım okunur.
                var tailStart = Math.Max(FingerprintChunkBytes, length - FingerprintChunkBytes);
                AppendChunk(stream, tailStart, (int)(length - tailStart), buffer, hash);
            }

            return Convert.ToHexStringLower(hash.GetCurrentHash());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public string? ReadText(string root, string relativePath, int maxBytes)
    {
        try
        {
            var file = new FileInfo(Path.Join(root, relativePath));
            if (!file.Exists || (file.Attributes & Options.AttributesToSkip) != 0 || file.Length > maxBytes)
            {
                return null;
            }

            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public IReadOnlyList<FileEntry> ListFiles(string root, string relativeDirectory)
    {
        try
        {
            var directory = new DirectoryInfo(Path.Join(root, relativeDirectory));
            if (!directory.Exists)
            {
                return [];
            }

            var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = Options.AttributesToSkip, RecurseSubdirectories = false };
            return directory.EnumerateFiles("*", options)
                .Select(file => new FileEntry(Path.GetRelativePath(root, file.FullName), file.Length, file.LastWriteTimeUtc))
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static void AppendChunk(FileStream stream, long offset, int count, byte[] buffer, XxHash64 hash)
    {
        stream.Position = offset;
        stream.ReadExactly(buffer, 0, count);
        hash.Append(buffer.AsSpan(0, count));
    }
}
