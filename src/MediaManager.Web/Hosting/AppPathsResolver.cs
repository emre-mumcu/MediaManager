using MediaManager.Application.Abstractions;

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
        var root = Absolute(options.DataRoot, nameof(StorageOptions.DataRoot))
            ?? Path.Combine(programDataPath, isDevelopment ? DevelopmentFolderName : ProductionFolderName);

        return new AppPaths(
            Root: root,
            Data: Path.Combine(root, "Data"),
            Cache: Absolute(options.CacheDirectory, nameof(StorageOptions.CacheDirectory)) ?? Path.Combine(root, "Cache"),
            Uploads: Path.Combine(root, "Uploads"),
            Transcoding: Absolute(options.TranscodingDirectory, nameof(StorageOptions.TranscodingDirectory)) ?? Path.Combine(root, "Transcoding"),
            Backups: Absolute(options.BackupDirectory, nameof(StorageOptions.BackupDirectory)) ?? Path.Combine(root, "Backups"),
            Logs: Path.Combine(root, "Logs"));
    }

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
