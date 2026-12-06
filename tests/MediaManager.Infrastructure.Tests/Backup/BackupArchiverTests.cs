using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using MediaManager.Infrastructure.Backup;
using MediaManager.Infrastructure.Configuration;
using MediaManager.Infrastructure.Security;
using MediaManager.Testing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Infrastructure.Tests.Backup;

/// <summary>
/// Yedek zip'i (İB 10.4): içerik, doğrulama (<c>integrity_check</c>), bozuk yedeğin reddi ve yedek parolasıyla çözülen taşınabilir
/// anahtar (Risks.md S8, T1).
/// </summary>
public sealed class BackupArchiverTests
{
    private const string Password = "çok-gizli-yedek-parolası";
    private static readonly DateTime Now = new(2026, 12, 6, 10, 30, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Backup_contains_database_settings_keys_uploads_and_a_portable_key_readable_with_the_password()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = DataProtection(database);
        var protector = services.GetRequiredService<IDataProtectionProvider>().CreateProtector("test");
        var secret = protector.Protect("2fa-sırrı");
        await File.WriteAllTextAsync(Path.Combine(database.Paths.Data, LocalSettingsFile.FileName), "{}", Ct);
        Directory.CreateDirectory(Path.Combine(database.Paths.Uploads, "covers"));
        await File.WriteAllTextAsync(Path.Combine(database.Paths.Uploads, "covers", "kapak.jpg"), "görsel", Ct);
        var password = services.GetRequiredService<BackupPasswordStore>();
        await password.SetAsync(Password, Now, Ct);
        Assert.Equal(new(true, Now), password.Status());

        await using var context = database.CreateContext();
        var archiver = new BackupArchiver(context, database.Paths, password, services.GetRequiredService<IKeyManager>());
        var (path, result) = await archiver.CreateAsync(database.Paths.Backups, Now, Ct);

        Assert.Equal(Path.Combine(database.Paths.Backups, "mm-backup-20261206-103000.zip"), path);
        Assert.True(result.Verified);
        Assert.True(result.HasPortableKey);
        Assert.Equal([Path.GetFileName(path)], Directory.GetFiles(database.Paths.Backups).Select(Path.GetFileName));
        await using (var zip = await ZipFile.OpenReadAsync(path, Ct))
        {
            var names = zip.Entries.Select(e => e.FullName).ToList();
            Assert.Contains("manifest.json", names);
            Assert.Contains("database.db", names);
            Assert.Contains(LocalSettingsFile.FileName, names);
            Assert.Contains("uploads/covers/kapak.jpg", names);
            Assert.Contains(names, n => n.StartsWith("keys/key-", StringComparison.Ordinal));

            using var reader = new StreamReader(await zip.GetEntry("portable-key.json")!.OpenAsync(Ct));
            var portable = await reader.ReadToEndAsync(Ct);
            var keyXml = Encoding.UTF8.GetString(PortableKey.Decrypt(portable, Password));
            var keyId = services.GetRequiredService<IKeyManager>().GetAllKeys().Single().KeyId;
            Assert.Contains(keyId.ToString(), keyXml, StringComparison.Ordinal);
            Assert.Contains("<masterKey", keyXml, StringComparison.Ordinal);
            Assert.ThrowsAny<CryptographicException>(() => PortableKey.Decrypt(portable, "yanlış-parola-1234"));
        }

        Assert.Equal("2fa-sırrı", protector.Unprotect(secret));
    }

    [Fact]
    public async Task Corrupt_or_foreign_files_fail_verification_and_only_backup_files_are_deleted()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = DataProtection(database);
        await using var context = database.CreateContext();
        var archiver = new BackupArchiver(
            context, database.Paths, services.GetRequiredService<BackupPasswordStore>(), services.GetRequiredService<IKeyManager>());
        var (path, result) = await archiver.CreateAsync(database.Paths.Backups, Now, Ct);
        Assert.False(result.HasPortableKey);
        Assert.True(await archiver.VerifyAsync(path, Ct));

        // Kesik dosya
        var truncated = Path.Combine(database.Paths.Backups, "kesik.zip");
        var bytes = await File.ReadAllBytesAsync(path, Ct);
        await File.WriteAllBytesAsync(truncated, bytes[..(bytes.Length / 2)], Ct);
        Assert.False(await archiver.VerifyAsync(truncated, Ct));

        // Zip geçerli ama veritabanı bozuk
        var garbage = Path.Combine(database.Paths.Backups, "bozuk.zip");
        await using (var zip = await ZipFile.OpenAsync(garbage, ZipArchiveMode.Create, Ct))
        {
            await using (var stream = await zip.CreateEntry("manifest.json").OpenAsync(Ct))
            {
                await stream.WriteAsync("{}"u8.ToArray(), Ct);
            }

            await using var db = await zip.CreateEntry("database.db").OpenAsync(Ct);
            await db.WriteAsync(RandomNumberGenerator.GetBytes(8192), Ct);
        }

        Assert.False(await archiver.VerifyAsync(garbage, Ct));

        archiver.Delete(garbage);
        Assert.True(File.Exists(garbage));
        archiver.Delete(path);
        Assert.False(File.Exists(path));
    }

    private static ServiceProvider DataProtection(TestDatabase database)
    {
        var services = new ServiceCollection();
        services.AddSingleton(database.Paths);
        services.AddDataProtection()
            .SetApplicationName(DataProtectionSetup.ApplicationName)
            .PersistKeysToFileSystem(new DirectoryInfo(DataProtectionSetup.KeysDirectory(database.Paths)))
            .ProtectKeysWithDpapi(protectToLocalMachine: false);
        services.AddSingleton<BackupPasswordStore>();
        return services.BuildServiceProvider();
    }
}
