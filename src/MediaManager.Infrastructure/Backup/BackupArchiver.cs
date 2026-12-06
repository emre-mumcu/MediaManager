using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Backup;
using MediaManager.Infrastructure.Configuration;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Infrastructure.Persistence.Sqlite;
using MediaManager.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Infrastructure.Backup;

/// <summary>
/// Yedek zip'i (Architecture §6.10, İB 10.4). İçerik: <c>manifest.json</c>, <c>database.db</c> (<c>VACUUM INTO</c> anlık görüntüsü),
/// <c>appsettings.Local.json</c>, <c>keys/</c> (bu makinenin DPAPI'siyle korunan Data Protection anahtarları), <c>uploads/</c> ve parola
/// belirlenmişse <c>portable-key.json</c>. Dosya önce geçici adla yazılır; yarım yedek kalmaz. Görsel cache'i ve medya yedeklenmez.
/// </summary>
internal sealed class BackupArchiver(MediaDbContext context, AppPaths paths, BackupPasswordStore password, IKeyManager keyManager) : IBackupArchiver
{
    internal const string FilePrefix = "mm-backup-";
    internal const string FileExtension = ".zip";
    internal const string ManifestEntry = "manifest.json";
    internal const string DatabaseEntry = "database.db";
    internal const string PortableKeyEntry = "portable-key.json";
    internal const string KeysFolder = "keys/";
    internal const string UploadsFolder = "uploads/";
    private const int ManifestFormat = 1;

    public string DefaultDirectory => paths.Backups;

    public async Task<(string Path, BackupArchiveResult Result)> CreateAsync(string directory, DateTime createdAtUtc, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, FilePrefix + createdAtUtc.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + FileExtension);
        var snapshot = path + ".db.tmp";
        var partial = path + ".tmp";
        try
        {
            await SnapshotAsync(snapshot, cancellationToken);
            if (!await IsIntactAsync(snapshot, cancellationToken))
            {
                throw new InvalidOperationException("Veritabanı anlık görüntüsü bütünlük denetiminden geçmedi.");
            }

            var portable = password.Load();
            var migration = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).LastOrDefault();
            await using (var stream = new FileStream(partial, FileMode.CreateNew, FileAccess.Write))
            await using (var zip = await ZipArchive.CreateAsync(stream, ZipArchiveMode.Create, leaveOpen: false, entryNameEncoding: null, cancellationToken))
            {
                await zip.CreateEntryFromFileAsync(snapshot, DatabaseEntry, CompressionLevel.Optimal, cancellationToken);
                var localSettings = Path.Combine(paths.Data, LocalSettingsFile.FileName);
                if (File.Exists(localSettings))
                {
                    await zip.CreateEntryFromFileAsync(localSettings, LocalSettingsFile.FileName, CompressionLevel.Optimal, cancellationToken);
                }

                await AddFolderAsync(zip, DataProtectionSetup.KeysDirectory(paths), KeysFolder, cancellationToken);
                await AddFolderAsync(zip, paths.Uploads, UploadsFolder, cancellationToken);
                if (portable is { } key)
                {
                    await WriteTextAsync(zip, PortableKeyEntry, PortableKey.Encrypt(key.Key, key.Salt, key.Iterations, ExportKeys()), cancellationToken);
                }

                var manifest = new BackupManifest(ManifestFormat, createdAtUtc, migration, portable is not null);
                await WriteTextAsync(zip, ManifestEntry, JsonSerializer.Serialize(manifest), cancellationToken);
            }

            File.Move(partial, path);
            var verified = await VerifyAsync(path, cancellationToken);
            return (path, new BackupArchiveResult(new FileInfo(path).Length, verified, portable is not null));
        }
        finally
        {
            File.Delete(snapshot);
            File.Delete(partial);
        }
    }

    public async Task<bool> VerifyAsync(string path, CancellationToken cancellationToken)
    {
        var extracted = Path.Combine(Path.GetTempPath(), "mm-verify-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            await using var zip = await ZipFile.OpenReadAsync(path, cancellationToken);
            if (zip.GetEntry(ManifestEntry) is null || zip.GetEntry(DatabaseEntry) is not { } database)
            {
                return false;
            }

            await database.ExtractToFileAsync(extracted, overwrite: false, cancellationToken);
            return await IsIntactAsync(extracted, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or SqliteException)
        {
            return false;
        }
        finally
        {
            File.Delete(extracted);
        }
    }

    public void Delete(string path)
    {
        // Yalnızca uygulamanın ürettiği yedek adları silinir.
        var name = Path.GetFileName(path);
        if (name.StartsWith(FilePrefix, StringComparison.Ordinal) && name.EndsWith(FileExtension, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(path);
        }
    }

    /// <summary>Veritabanı dosyası açılabiliyor ve <c>PRAGMA integrity_check</c> yalnızca "ok" dönüyorsa <c>true</c>.</summary>
    internal static async Task<bool> IsIntactAsync(string databasePath, CancellationToken cancellationToken)
    {
        var connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString();
        try
        {
            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            connection.CreateCollation(TurkishCollation.Name, TurkishCollation.Compare);
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA integrity_check;";
            var results = new List<string>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                results.Add(reader.GetString(0));
            }

            return results is ["ok"];
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    private async Task SnapshotAsync(string target, CancellationToken cancellationToken)
    {
        var connection = context.Database.GetDbConnection();
        await context.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "VACUUM INTO $path;";
            command.Parameters.Add(new SqliteParameter("$path", target));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    /// <summary>İptal edilmemiş Data Protection anahtarlarının çözülmüş XML'i (başka makinede yeniden korunmak üzere).</summary>
    private byte[] ExportKeys()
    {
        var root = new XElement("keys");
        foreach (var key in keyManager.GetAllKeys().Where(key => !key.IsRevoked))
        {
            var descriptor = key.Descriptor.ExportToXml();
            root.Add(new XElement(
                "key",
                new XAttribute("id", key.KeyId),
                new XAttribute("version", 1),
                new XElement("creationDate", key.CreationDate),
                new XElement("activationDate", key.ActivationDate),
                new XElement("expirationDate", key.ExpirationDate),
                new XElement(
                    "descriptor",
                    new XAttribute("deserializerType", descriptor.DeserializerType.AssemblyQualifiedName!),
                    descriptor.SerializedDescriptorElement)));
        }

        return Encoding.UTF8.GetBytes(root.ToString(SaveOptions.DisableFormatting));
    }

    private static async Task AddFolderAsync(ZipArchive zip, string folder, string prefix, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            var entry = prefix + Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/');
            await zip.CreateEntryFromFileAsync(file, entry, CompressionLevel.Optimal, cancellationToken);
        }
    }

    private static async Task WriteTextAsync(ZipArchive zip, string name, string content, CancellationToken cancellationToken)
    {
        await using var stream = await zip.CreateEntry(name).OpenAsync(cancellationToken);
        await stream.WriteAsync(Encoding.UTF8.GetBytes(content), cancellationToken);
    }

    internal sealed record BackupManifest(int Format, DateTime CreatedAt, string? Migration, bool HasPortableKey);
}
