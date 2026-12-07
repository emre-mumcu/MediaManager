namespace MediaManager.Application.Storage;

/// <summary>Kullanılan veri kökünün nereden geldiği (ADR-0037).</summary>
public enum DataRootSource
{
    /// <summary>Varsayılan klasör (<c>%ProgramData%\MediaManager</c>).</summary>
    Default,

    /// <summary>Kurulum sihirbazında veya yönetim panelinde seçilen klasör (<c>location.json</c>).</summary>
    Selected,

    /// <summary>Yapılandırmada açıkça verilen klasör (<c>MediaManager:Storage:DataRoot</c>); arayüzden değiştirilemez.</summary>
    Configuration,
}

/// <summary>Uygulamanın bu süreçte kullandığı veri kökü ve seçimin saklandığı dosya. Açılışta bir kez belirlenir.</summary>
/// <param name="CurrentRoot">Kullanılan veri kökü.</param>
/// <param name="DefaultRoot">Varsayılan veri kökü; <paramref name="LocationFile"/> bunun içindedir.</param>
/// <param name="LocationFile">Seçilen kökü ve daha önce kullanılan kökleri tutan dosya.</param>
/// <param name="Source">Kökün kaynağı.</param>
public sealed record DataRootLocation(string CurrentRoot, string DefaultRoot, string LocationFile, DataRootSource Source)
{
    public bool IsLocked => Source == DataRootSource.Configuration;
}

/// <summary>Bir klasörün veri kökü olarak durumu.</summary>
public enum DataRootContent
{
    /// <summary>Klasör yok; seçilirse oluşturulur.</summary>
    Missing,

    /// <summary>Klasör boş.</summary>
    Empty,

    /// <summary>Klasörde MediaManager verisi (veritabanı) var.</summary>
    MediaManagerData,

    /// <summary>Klasörde başka dosyalar var; veri kökü olarak kullanılamaz.</summary>
    Other,
}

/// <summary>Daha önce kullanılmış veya bilinen bir veri kökü.</summary>
public sealed record DataRootCandidate(string Path, DataRootContent Content, bool IsCurrent);

/// <summary>Klasör gezginindeki bir klasör veya sürücü.</summary>
public sealed record FolderEntry(string Name, string Path);

/// <summary>Klasör gezgininin bir görünümü.</summary>
/// <param name="Path">Gösterilen klasör; <c>null</c> ise sürücüler listelenir.</param>
/// <param name="Parent">Üst klasör; <c>null</c> ve <paramref name="Path"/> doluysa üst seviye sürücü listesidir.</param>
/// <param name="Folders">Alt klasörler veya sürücüler.</param>
/// <param name="Unavailable">Klasör okunamadı (yok, erişim izni yok veya ağ yolu).</param>
public sealed record FolderListing(string? Path, string? Parent, IReadOnlyList<FolderEntry> Folders, bool Unavailable);

/// <summary>Veri kökü değiştirme hatası. Metin anahtarları UiText <c>DataRoot.Error.*</c>.</summary>
public enum DataRootError
{
    Forbidden,
    Locked,
    SetupCompleted,
    NotAbsolute,
    NetworkPath,
    SameAsCurrent,
    NotEmpty,
    OverlapsLibrary,
    NotWritable,
    ConfirmationRequired,
}

/// <summary>
/// Veri kökü klasörleriyle ilgili dosya sistemi işlemleri ve seçim dosyası (Infrastructure, ADR-0037). Uygulama medya klasörlerine
/// hiçbir şey yazmaz; bu sözleşme yalnızca veri kökü adaylarına dokunur.
/// </summary>
public interface IDataRootStore
{
    DataRootContent Inspect(string path);

    bool IsNetworkPath(string path);

    /// <summary>
    /// Klasörü gerekirse oluşturur, istenirse erişimi SYSTEM, Administrators ve uygulama hesabıyla sınırlar ve yazılabildiğini sınar.
    /// Başarısızsa <c>false</c>.
    /// </summary>
    bool TryPrepare(string path, bool restrictPermissions);

    /// <summary>Daha önce seçilmiş kökler, en yeniden eskiye.</summary>
    IReadOnlyList<string> History();

    /// <summary>Kökü seçim dosyasına yazar; uygulama bir sonraki açılışta bu kökü kullanır.</summary>
    void Select(string path);

    FolderListing Browse(string? path);
}

/// <summary>Klasör yollarının karşılaştırılması (Windows: büyük/küçük harf duyarsız, ordinal).</summary>
public static class FolderPaths
{
    /// <summary>Mutlak yolu tam biçime getirir ve sondaki ayırıcıyı kaldırır (sürücü kökü hariç).</summary>
    public static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    public static bool AreSame(string first, string second) =>
        string.Equals(Normalize(first), Normalize(second), StringComparison.OrdinalIgnoreCase);

    /// <summary>Biri diğerinin içinde veya ikisi aynı klasör.</summary>
    public static bool Overlap(string first, string second)
    {
        var a = WithSeparator(Path.GetFullPath(first));
        var b = WithSeparator(Path.GetFullPath(second));
        return a.StartsWith(b, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a, StringComparison.OrdinalIgnoreCase);
    }

    private static string WithSeparator(string path) =>
        Path.EndsInDirectorySeparator(path) ? path : path + Path.DirectorySeparatorChar;
}
