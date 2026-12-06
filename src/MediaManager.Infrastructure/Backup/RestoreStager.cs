using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Backup;
using MediaManager.Infrastructure.Configuration;
using MediaManager.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Infrastructure.Backup;

/// <inheritdoc cref="IRestoreStager"/>
internal sealed partial class RestoreStager(
    MediaDbContext context, AppPaths paths, IBackupArchiver archiver, TimeProvider timeProvider, ILoggerFactory loggerFactory) : IRestoreStager
{
    internal const string KeysLocal = "local";
    internal const string KeysPortable = "portable";
    internal const string KeysNone = "none";

    private static readonly XNamespace DataProtectionNamespace = "http://schemas.asp.net/2015/03/dataProtection";

    public IReadOnlyList<RestorableBackup> List(string directory) =>
        Directory.Exists(directory)
            ? new DirectoryInfo(directory).EnumerateFiles(BackupArchiver.FilePrefix + "*" + BackupArchiver.FileExtension)
                .Where(file => FileNamePattern().IsMatch(file.Name))
                .OrderByDescending(file => file.Name, StringComparer.Ordinal)
                .Select(file => new RestorableBackup(file.Name, file.LastWriteTimeUtc, file.Length))
                .ToList()
            : [];

    public string? Resolve(string directory, string fileName)
    {
        if (!FileNamePattern().IsMatch(fileName))
        {
            return null;
        }

        var path = Path.Combine(directory, fileName);
        return File.Exists(path) ? path : null;
    }

    public async Task<RestoreInspection> InspectAsync(string path, string? password, CancellationToken cancellationToken)
    {
        if (!await archiver.VerifyAsync(path, cancellationToken))
        {
            return new RestoreInspection(false, false, false, false, false);
        }

        await using var zip = await ZipFile.OpenReadAsync(path, cancellationToken);
        var manifest = await ReadJsonAsync<BackupArchiver.BackupManifest>(zip, BackupArchiver.ManifestEntry, cancellationToken);
        var knownSchema = manifest?.Migration is null || context.Database.GetMigrations().Contains(manifest.Migration, StringComparer.Ordinal);
        var portable = zip.GetEntry(BackupArchiver.PortableKeyEntry);
        var localKeys = await LocalKeysUsableAsync(zip, cancellationToken);
        var accepted = password is not null && portable is not null && await DecryptPortableAsync(portable, password, cancellationToken) is not null;
        return new RestoreInspection(true, knownSchema, portable is not null, localKeys, accepted);
    }

    public async Task StageAsync(RestoreRequest request, string? preRestoreBackupPath, CancellationToken cancellationToken)
    {
        var staging = RestoreFiles.StagingDirectory(paths.Data);
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, recursive: true);
        }

        Directory.CreateDirectory(staging);
        await using var zip = await ZipFile.OpenReadAsync(request.BackupPath, cancellationToken);
        foreach (var entry in zip.Entries)
        {
            var target = entry.FullName switch
            {
                BackupArchiver.DatabaseEntry => RestoreFiles.DatabaseFileName,
                LocalSettingsFile.FileName => LocalSettingsFile.FileName,
                _ when entry.FullName.StartsWith(BackupArchiver.UploadsFolder, StringComparison.Ordinal) && entry.Name.Length > 0 =>
                    Path.Combine(RestoreFiles.UploadsFolderName, entry.FullName[BackupArchiver.UploadsFolder.Length..]),
                _ => null,
            };
            if (target is not null)
            {
                await ExtractAsync(entry, staging, target, cancellationToken);
            }
        }

        string keysSource;
        var stagedKeys = Path.Combine(staging, RestoreFiles.KeysFolderName);
        if (await LocalKeysUsableAsync(zip, cancellationToken))
        {
            foreach (var entry in KeyEntries(zip))
            {
                await ExtractAsync(entry, staging, Path.Combine(RestoreFiles.KeysFolderName, entry.Name), cancellationToken);
            }

            keysSource = KeysLocal;
        }
        else if (request.Password is { } password && zip.GetEntry(BackupArchiver.PortableKeyEntry) is { } portable
            && await DecryptPortableAsync(portable, password, cancellationToken) is { } keys)
        {
            Directory.CreateDirectory(stagedKeys);
            var encryptor = new DpapiXmlEncryptor(protectToLocalMachine: true, loggerFactory);
            foreach (var key in XElement.Parse(Encoding.UTF8.GetString(keys)).Elements("key"))
            {
                Protect(key, encryptor);
                var id = Guid.Parse(key.Attribute("id")!.Value);
                await File.WriteAllTextAsync(
                    Path.Combine(stagedKeys, "key-" + id.ToString("D", CultureInfo.InvariantCulture) + ".xml"), key.ToString(), cancellationToken);
            }

            keysSource = KeysPortable;
        }
        else
        {
            keysSource = KeysNone;
        }

        var marker = new RestoreMarker(
            Path.GetFileName(request.BackupPath), preRestoreBackupPath, keysSource, keysSource == KeysNone, request.UserId,
            timeProvider.GetUtcNow().UtcDateTime);
        RestoreFiles.WriteMarker(Path.Combine(staging, RestoreFiles.MarkerFileName), marker);
    }

    /// <summary>Şifreli bölümler bu makinenin DPAPI'siyle çözülebiliyor mu (aynı makine). Anahtar yoksa <c>false</c>.</summary>
    private async Task<bool> LocalKeysUsableAsync(ZipArchive zip, CancellationToken cancellationToken)
    {
        var entries = KeyEntries(zip).ToList();
        if (entries.Count == 0)
        {
            return false;
        }

        var decryptor = new DpapiXmlDecryptor(services: null);
        try
        {
            foreach (var entry in entries)
            {
                await using var stream = await entry.OpenAsync(cancellationToken);
                var key = await XElement.LoadAsync(stream, LoadOptions.None, cancellationToken);
                foreach (var secret in key.Descendants(DataProtectionNamespace + "encryptedSecret").ToList())
                {
                    decryptor.Decrypt(secret.Elements().Single());
                }
            }

            return true;
        }
        catch (Exception exception) when (exception is CryptographicException or InvalidOperationException or System.Xml.XmlException)
        {
            return false;
        }
    }

    private static async Task<byte[]?> DecryptPortableAsync(ZipArchiveEntry entry, string password, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(await entry.OpenAsync(cancellationToken));
        try
        {
            return PortableKey.Decrypt(await reader.ReadToEndAsync(cancellationToken), password);
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Şifrelenmesi gereken öğeleri (<c>requiresEncryption="true"</c>) Data Protection'ın dosya biçimiyle yeniden korur.</summary>
    private static void Protect(XElement key, DpapiXmlEncryptor encryptor)
    {
        var secrets = key.Descendants()
            .Where(element => string.Equals((string?)element.Attribute(DataProtectionNamespace + "requiresEncryption"), "true", StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var secret in secrets)
        {
            var encrypted = encryptor.Encrypt(new XElement(secret));
            secret.ReplaceWith(new XElement(
                DataProtectionNamespace + "encryptedSecret",
                new XAttribute("decryptorType", encrypted.DecryptorType.AssemblyQualifiedName!),
                encrypted.EncryptedElement));
        }
    }

    private static IEnumerable<ZipArchiveEntry> KeyEntries(ZipArchive zip) =>
        zip.Entries.Where(entry => entry.FullName.StartsWith(BackupArchiver.KeysFolder, StringComparison.Ordinal)
            && entry.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !entry.Name.Contains('/', StringComparison.Ordinal));

    /// <summary>Zip içindeki adın hazırlık klasörünün dışına çıkmasını engeller (zip slip).</summary>
    private static async Task ExtractAsync(ZipArchiveEntry entry, string root, string relative, CancellationToken cancellationToken)
    {
        var fullRoot = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        var target = Path.GetFullPath(Path.Combine(root, relative));
        if (!target.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Yedekte geçersiz dosya adı var.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await entry.ExtractToFileAsync(target, overwrite: true, cancellationToken);
    }

    private static async Task<T?> ReadJsonAsync<T>(ZipArchive zip, string name, CancellationToken cancellationToken)
    {
        if (zip.GetEntry(name) is not { } entry)
        {
            return default;
        }

        await using var stream = await entry.OpenAsync(cancellationToken);
        return await JsonSerializer.DeserializeAsync<T>(stream, cancellationToken: cancellationToken);
    }

    [GeneratedRegex(@"^mm-backup-\d{8}-\d{6}\.zip$", RegexOptions.CultureInvariant)]
    private static partial Regex FileNamePattern();
}
