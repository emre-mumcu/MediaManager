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

    /// <summary>
    /// Klasörün erişilebilirliği (Architecture §6.2): yok veya bağlı değilse <see cref="Domain.Libraries.SourceStatus.Offline"/>, var ama
    /// okunamıyorsa <see cref="Domain.Libraries.SourceStatus.AccessDenied"/>. Ağ yollarında uzun sürebilir; çağıran zaman aşımı uygular.
    /// </summary>
    Domain.Libraries.SourceStatus ProbeFolder(string path);

    /// <summary>
    /// Yol eşlenmiş bir ağ sürücüsünde mi (<c>Z:</c>). Windows servisi kullanıcının eşlediği sürücüleri göremez; UNC yolu
    /// kullanılmalıdır (P0 §6).
    /// </summary>
    bool IsMappedNetworkDrive(string path);

    /// <summary>Klasördeki bütün dosyaları alt klasörlerle birlikte listeler; erişilemeyen alt klasörler atlanır.</summary>
    IEnumerable<FileEntry> EnumerateFiles(string root, CancellationToken cancellationToken);

    /// <summary>
    /// Tek bir dosyanın güncel bilgisini döndürür. Dosya yoksa, gizli/sistem dosyasıysa veya bir reparse point
    /// (symlink/junction hedefi) ise <c>null</c> döner (Risks.md S3). Yol daha önce doğrulanmış olmalıdır.
    /// </summary>
    FileEntry? GetFile(string root, string relativePath);

    /// <summary>
    /// Taşınan dosya tespiti için parmak izi (ADR-0018): boyut + ilk ve son 1 MB üzerinden XxHash64, onaltılık. Dosya yalnızca
    /// okunur. Dosya yoksa, gizli/sistem/reparse point ise veya okunamıyorsa <see langword="null"/>.
    /// </summary>
    string? ComputeFingerprint(string root, string relativePath);

    /// <summary>
    /// Küçük bir metin dosyasını (NFO) salt okunur okur; BOM varsa kodlamasını, yoksa UTF-8 kullanır. Dosya yoksa, gizli/sistem/reparse
    /// point ise, <paramref name="maxBytes"/> değerinden büyükse veya okunamıyorsa <see langword="null"/>.
    /// </summary>
    string? ReadText(string root, string relativePath, int maxBytes);

    /// <summary>
    /// Bir alt klasördeki dosyalar (alt klasörlere inmeden); yollar <paramref name="root"/>'a göreli. Klasör yoksa veya okunamıyorsa
    /// boş liste. Gizli, sistem ve reparse point girdiler listelenmez.
    /// </summary>
    IReadOnlyList<FileEntry> ListFiles(string root, string relativeDirectory);
}
