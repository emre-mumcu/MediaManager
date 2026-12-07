using MediaManager.Application.Abstractions;
using MediaManager.Infrastructure.Backup;
using MediaManager.Application.Storage;
using MediaManager.Infrastructure.Configuration;
using MediaManager.Infrastructure.Storage;

namespace MediaManager.Web.Hosting;

/// <summary>Veri dizinlerinin ve yapılandırma kaynaklarının hazırlanması.</summary>
internal static class HostingSetup
{
    /// <summary>
    /// Veri dizinlerini çözümler ve oluşturur, <c>appsettings.Local.json</c> dosyasını yapılandırmaya ekler
    /// ve <see cref="AppPaths"/> nesnesini DI'a kaydeder. Web uygulaması ve <c>reset-admin</c> aracı aynı çözümlemeyi kullanır.
    /// </summary>
    public static AppPaths AddMediaManagerPaths(this IHostApplicationBuilder builder)
    {
        // Veri kökü Local dosyası eklenmeden önce okunur: Local dosyası bu kökün içindedir. Sıra (ADR-0037): yapılandırmada açıkça
        // verilen kök → varsayılan kökteki location.json'da seçilen kök → varsayılan kök.
        var configuredRoot = builder.Configuration.GetSection(StorageOptions.SectionName)[nameof(StorageOptions.DataRoot)];
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var isDevelopment = builder.Environment.IsDevelopment();
        var defaultRoot = AppPathsResolver.DefaultRoot(isDevelopment, programData);
        var locationFile = Path.Combine(defaultRoot, DataRootLocationFile.FileName);
        var (dataRoot, source) = AppPathsResolver.SelectRoot(configuredRoot, () => DataRootLocationFile.Read(locationFile).Selected);

        var preliminary = AppPathsResolver.Resolve(new StorageOptions { DataRoot = dataRoot }, isDevelopment, programData);
        // Hazırlanan geri yükleme (İB 10.5, ADR-0036) veritabanı ve yerel ayarlar okunmadan önce uygulanır.
        RestoreFiles.ApplyDataFiles(preliminary.Data);
        LocalSettings.Insert(builder.Configuration, Path.Combine(preliminary.Data, LocalSettingsFile.FileName));

        var options = builder.Configuration.GetSection(StorageOptions.SectionName).Get<StorageOptions>() ?? new StorageOptions();
        options.DataRoot = dataRoot;

        var paths = AppPathsResolver.Resolve(options, isDevelopment, programData);
        foreach (var directory in paths.All)
        {
            Directory.CreateDirectory(directory);
        }

        RestoreFiles.ApplyUploads(preliminary.Data, paths.Uploads);
        builder.Services.AddSingleton(paths);
        builder.Services.AddSingleton(new DataRootLocation(paths.Root, defaultRoot, locationFile, source));
        return paths;
    }
}
