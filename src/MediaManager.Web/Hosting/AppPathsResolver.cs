using MediaManager.Application.Abstractions;
using MediaManager.Application.Storage;

namespace MediaManager.Web.Hosting;

/// <summary>
/// Yapılandırmadan uygulama dizinlerini çözümler (P0 §16). Saf hesaplama yapar; dizin oluşturmaz.
/// </summary>
internal static class AppPathsResolver
{
    internal const string ProductionFolderName = "MediaManager";
    internal const string DevelopmentFolderName = "MediaManager-Dev";

    /// <param name="options">Depolama ayarları.</param>
    /// <param name="isDevelopment">Geliştirme ortamında varsayılan kök <c>MediaManager-Dev</c> olur.</param>
    /// <param name="programDataPath">Genellikle <c>C:\ProgramData</c>.</param>
    public static AppPaths Resolve(StorageOptions options, bool isDevelopment, string programDataPath)
    {
        var root = Absolute(options.DataRoot, nameof(StorageOptions.DataRoot)) ?? DefaultRoot(isDevelopment, programDataPath);

        return new AppPaths(
            Root: root,
            Data: Path.Combine(root, "Data"),
            Cache: Absolute(options.CacheDirectory, nameof(StorageOptions.CacheDirectory)) ?? Path.Combine(root, "Cache"),
            Uploads: Path.Combine(root, "Uploads"),
            Transcoding: Absolute(options.TranscodingDirectory, nameof(StorageOptions.TranscodingDirectory)) ?? Path.Combine(root, "Transcoding"),
            Backups: Absolute(options.BackupDirectory, nameof(StorageOptions.BackupDirectory)) ?? Path.Combine(root, "Backups"),
            Logs: Path.Combine(root, "Logs"));
    }

    /// <summary>
    /// Veri kökünün kaynağı (ADR-0037): yapılandırmada açıkça verilen kök → seçim dosyasındaki kök → varsayılan kök (<c>null</c>).
    /// Yapılandırmada kök varsa seçim dosyası okunmaz.
    /// </summary>
    public static (string? Root, DataRootSource Source) SelectRoot(string? configuredRoot, Func<string?> readSelectedRoot)
    {
        if (!string.IsNullOrWhiteSpace(configuredRoot))
        {
            return (configuredRoot, DataRootSource.Configuration);
        }

        return readSelectedRoot() is { } selected ? (selected, DataRootSource.Selected) : (null, DataRootSource.Default);
    }

    /// <summary>Varsayılan veri kökü; seçim dosyası (<c>location.json</c>) her zaman burada durur.</summary>
    public static string DefaultRoot(bool isDevelopment, string programDataPath) =>
        Path.Combine(programDataPath, isDevelopment ? DevelopmentFolderName : ProductionFolderName);

    private static string? Absolute(string? path, string settingName)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        if (!Path.IsPathFullyQualified(path))
        {
            throw new InvalidOperationException(
                $"'{StorageOptions.SectionName}:{settingName}' mutlak bir yol olmalıdır (verilen: '{path}').");
        }

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }
}
