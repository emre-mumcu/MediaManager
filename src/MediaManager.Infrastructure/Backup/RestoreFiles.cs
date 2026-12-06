using System.Text.Json;
using MediaManager.Infrastructure.Configuration;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Infrastructure.Security;

namespace MediaManager.Infrastructure.Backup;

/// <summary>Hazırlanan geri yüklemenin bilgisi (<c>restore\restore.json</c>; uygulanınca <c>restore-applied.json</c>).</summary>
internal sealed record RestoreMarker(
    string BackupFileName, string? PreRestoreBackupPath, string KeysSource, bool ResetTwoFactor, Guid UserId, DateTime RequestedAt);

/// <summary>
/// Hazırlanan geri yüklemeyi uygulama başlarken, veritabanı ve Data Protection açılmadan uygular (ADR-0036). Sıra:
/// <see cref="ApplyDataFiles"/> (veritabanı, <c>appsettings.Local.json</c>, anahtarlar) yerel ayar dosyası yapılandırmaya eklenmeden önce,
/// <see cref="ApplyUploads"/> dizinler çözüldükten sonra. Anahtarlar birleştirilir (mevcutlar silinmez); işaret dosyası en son taşınır.
/// </summary>
public static class RestoreFiles
{
    internal const string StagingFolderName = "restore";
    internal const string MarkerFileName = "restore.json";
    internal const string AppliedMarkerFileName = "restore-applied.json";
    internal const string DatabaseFileName = "database.db";
    internal const string KeysFolderName = "keys";
    internal const string UploadsFolderName = "uploads";

    internal static string StagingDirectory(string dataDirectory) => Path.Combine(dataDirectory, StagingFolderName);

    /// <summary>Hazır bir geri yükleme varsa veritabanını, yerel ayarları ve anahtarları yerine koyar.</summary>
    /// <returns>Uygulandıysa <c>true</c>.</returns>
    public static bool ApplyDataFiles(string dataDirectory)
    {
        var staging = StagingDirectory(dataDirectory);
        var marker = Path.Combine(staging, MarkerFileName);
        if (!File.Exists(marker))
        {
            // Yarım kalmış hazırlık uygulanmaz.
            if (Directory.Exists(staging) && !File.Exists(Path.Combine(dataDirectory, AppliedMarkerFileName)))
            {
                Directory.Delete(staging, recursive: true);
            }

            return false;
        }

        var database = Path.Combine(dataDirectory, SqliteDatabase.FileName);
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            File.Delete(database + suffix);
        }

        File.Move(Path.Combine(staging, DatabaseFileName), database);

        var localSettings = Path.Combine(staging, LocalSettingsFile.FileName);
        if (File.Exists(localSettings))
        {
            File.Move(localSettings, Path.Combine(dataDirectory, LocalSettingsFile.FileName), overwrite: true);
        }

        var stagedKeys = Path.Combine(staging, KeysFolderName);
        if (Directory.Exists(stagedKeys))
        {
            var keys = Path.Combine(dataDirectory, DataProtectionSetup.KeysDirectoryName);
            Directory.CreateDirectory(keys);
            foreach (var file in Directory.EnumerateFiles(stagedKeys, "*.xml"))
            {
                var target = Path.Combine(keys, Path.GetFileName(file));
                if (!File.Exists(target))
                {
                    File.Copy(file, target);
                }
            }
        }

        File.Move(marker, Path.Combine(dataDirectory, AppliedMarkerFileName), overwrite: true);
        return true;
    }

    /// <summary>Uygulanan geri yüklemenin yüklenen görsellerini yerine koyar ve hazırlık klasörünü siler.</summary>
    public static void ApplyUploads(string dataDirectory, string uploadsDirectory)
    {
        var staging = StagingDirectory(dataDirectory);
        if (!Directory.Exists(staging) || !File.Exists(Path.Combine(dataDirectory, AppliedMarkerFileName)))
        {
            return;
        }

        if (Directory.Exists(uploadsDirectory))
        {
            Directory.Delete(uploadsDirectory, recursive: true);
        }

        var stagedUploads = Path.Combine(staging, UploadsFolderName);
        if (Directory.Exists(stagedUploads))
        {
            CopyDirectory(stagedUploads, uploadsDirectory);
        }

        Directory.CreateDirectory(uploadsDirectory);
        Directory.Delete(staging, recursive: true);
    }

    internal static void WriteMarker(string path, RestoreMarker marker) => File.WriteAllText(path, JsonSerializer.Serialize(marker));

    internal static RestoreMarker? ReadMarker(string path) =>
        File.Exists(path) ? JsonSerializer.Deserialize<RestoreMarker>(File.ReadAllText(path)) : null;

    private static void CopyDirectory(string source, string target)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }
    }
}
