namespace MediaManager.Application.Abstractions;

/// <summary>Bir klasörde bulunan dosya.</summary>
/// <param name="RelativePath">Klasöre göreli yol (<c>\</c> ayraçlı).</param>
/// <param name="SizeBytes">Dosya boyutu.</param>
/// <param name="ModifiedAtUtc">Son değiştirilme zamanı (UTC).</param>
public sealed record FileEntry(string RelativePath, long SizeBytes, DateTime ModifiedAtUtc);

/// <summary>
/// Medya klasörlerine salt okunur erişim (CLAUDE.md §5: uygulama medya klasörlerine yazmaz).
/// Gizli, sistem ve reparse point (junction/symlink) girdileri listelenmez (Risks.md S3).
/// </summary>
public interface IMediaFileSystem
{
    bool DirectoryExists(string path);

    /// <summary>Klasördeki bütün dosyaları alt klasörlerle birlikte listeler; erişilemeyen alt klasörler atlanır.</summary>
    IEnumerable<FileEntry> EnumerateFiles(string root, CancellationToken cancellationToken);

    /// <summary>
    /// Tek bir dosyanın güncel bilgisini döndürür. Dosya yoksa, gizli/sistem dosyasıysa veya bir reparse point
    /// (symlink/junction hedefi) ise <c>null</c> döner (Risks.md S3). Yol daha önce doğrulanmış olmalıdır.
    /// </summary>
    FileEntry? GetFile(string root, string relativePath);
}
