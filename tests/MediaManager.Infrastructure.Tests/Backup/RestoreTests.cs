using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml.Linq;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Backup;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Backup;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Infrastructure.Security;
using MediaManager.Testing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Infrastructure.Tests.Backup;

/// <summary>
/// Geri yükleme (İB 10.5, ADR-0036): hazırlık, açılışta uygulama ve sonlandırma. Başka makine, yedekteki anahtar dosyalarının bu makinede
/// çözülemez hale getirilmesiyle taklit edilir (Risks.md S8): taşınabilir anahtarla 2FA verisi korunur, parolasız senaryoda 2FA sıfırlanır.
/// </summary>
public sealed class RestoreTests
{
    private const string Password = "yedek-parolası-123";
    private static readonly DateTime Now = new(2026, 12, 6, 10, 30, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Same_machine_restore_replaces_data_keeps_keys_and_is_finalized()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var services = DataProtection(database);
        var user = await database.CreateUserAsync(userName: "ayse");
        var secret = services.GetRequiredService<IDataProtectionProvider>().CreateProtector("2fa").Protect("sır");
        await File.WriteAllTextAsync(Path.Combine(database.Paths.Uploads, "kapak.jpg"), "eski", Ct);
        var backupPath = await CreateBackupAsync(database, services);

        // Yedekten sonra değişen durum
        await database.CreateUserAsync(userName: "sonradan");
        File.Delete(Path.Combine(database.Paths.Uploads, "kapak.jpg"));
        await File.WriteAllTextAsync(Path.Combine(database.Paths.Uploads, "yeni.jpg"), "yeni", Ct);

        await using (var context = database.CreateContext())
        {
            var stager = Stager(context, database);
            var inspection = await stager.InspectAsync(backupPath, null, Ct);
            Assert.Equal(new RestoreInspection(true, true, false, true, false), inspection);
            Assert.False(inspection.ResetsTwoFactor);
            await stager.StageAsync(new RestoreRequest(backupPath, null, user), preRestoreBackupPath: backupPath, Ct);
        }

        SqliteConnection.ClearAllPools();
        Assert.True(RestoreFiles.ApplyDataFiles(database.Paths.Data));
        RestoreFiles.ApplyUploads(database.Paths.Data, database.Paths.Uploads);

        Assert.Equal(["kapak.jpg"], Directory.GetFiles(database.Paths.Uploads).Select(Path.GetFileName));
        Assert.False(Directory.Exists(Path.Combine(database.Paths.Data, "restore")));
        Assert.Equal("sır", services.GetRequiredService<IDataProtectionProvider>().CreateProtector("2fa").Unprotect(secret));

        await using (var context = database.CreateContext())
        {
            Assert.Equal(["ayse"], await context.Database.SqlQueryRaw<string>("SELECT UserName AS Value FROM AspNetUsers").ToListAsync(Ct));
            var twoFactor = new RecordingTwoFactor();
            await Finalizer(context, database, twoFactor, user).FinalizeAsync(Ct);
            Assert.Empty(twoFactor.Disabled);
            var record = await context.BackupRecords.SingleAsync(Ct);
            Assert.Equal((BackupKind.PreRestore, backupPath, user), (record.Kind, record.FilePath, record.CreatedByUserId));
            Assert.Equal("backup.restored", (await context.AuditLog.SingleAsync(e => e.Action == "backup.restored", Ct)).Action);
        }

        Assert.False(File.Exists(Path.Combine(database.Paths.Data, "restore-applied.json")));
    }

    [Fact]
    public async Task Other_machine_restore_uses_the_portable_key_or_resets_two_factor_without_it()
    {
        using var source = await TestDatabase.CreateAsync();
        await using var sourceServices = DataProtection(source);
        var sourceUser = await source.CreateUserAsync(userName: "ayse");
        var secret = sourceServices.GetRequiredService<IDataProtectionProvider>().CreateProtector("2fa").Protect("sır");
        await sourceServices.GetRequiredService<BackupPasswordStore>().SetAsync(Password, Now, Ct);
        var backupPath = await CreateBackupAsync(source, sourceServices);
        await MakeKeysForeignAsync(backupPath);

        // Parolayla: anahtarlar bu makine için yeniden korunur, eski 2FA verisi çözülür.
        using (var target = await TestDatabase.CreateAsync())
        {
            await using (var context = target.CreateContext())
            {
                var stager = Stager(context, target);
                Assert.False((await stager.InspectAsync(backupPath, "yanlış-parola-000", Ct)).PasswordAccepted);
                var inspection = await stager.InspectAsync(backupPath, Password, Ct);
                Assert.Equal(new RestoreInspection(true, true, true, false, true), inspection);
                Assert.False(inspection.ResetsTwoFactor);
                await stager.StageAsync(new RestoreRequest(backupPath, Password, sourceUser), null, Ct);
            }

            SqliteConnection.ClearAllPools();
            Assert.True(RestoreFiles.ApplyDataFiles(target.Paths.Data));
            await using var targetServices = DataProtection(target);
            Assert.Equal("sır", targetServices.GetRequiredService<IDataProtectionProvider>().CreateProtector("2fa").Unprotect(secret));
            Assert.DoesNotContain("<masterKey", string.Concat(Directory.GetFiles(DataProtectionSetup.KeysDirectory(target.Paths)).Select(File.ReadAllText)), StringComparison.Ordinal);

            await using var finalContext = target.CreateContext();
            var twoFactor = new RecordingTwoFactor();
            await Finalizer(finalContext, target, twoFactor, sourceUser).FinalizeAsync(Ct);
            Assert.Empty(twoFactor.Disabled);
        }

        // Parolasız: anahtarlar getirilmez, bütün kullanıcıların 2FA'sı sıfırlanır.
        using (var target = await TestDatabase.CreateAsync())
        {
            await using (var context = target.CreateContext())
            {
                var stager = Stager(context, target);
                Assert.True((await stager.InspectAsync(backupPath, null, Ct)).ResetsTwoFactor);
                await stager.StageAsync(new RestoreRequest(backupPath, null, sourceUser), null, Ct);
            }

            SqliteConnection.ClearAllPools();
            Assert.True(RestoreFiles.ApplyDataFiles(target.Paths.Data));
            await using var finalContext = target.CreateContext();
            var twoFactor = new RecordingTwoFactor();
            await Finalizer(finalContext, target, twoFactor, sourceUser).FinalizeAsync(Ct);
            Assert.Equal([sourceUser], twoFactor.Disabled);
        }
    }

    [Fact]
    public async Task Incomplete_staging_is_discarded_and_names_outside_the_pattern_are_not_resolved()
    {
        using var database = await TestDatabase.CreateAsync();
        var staging = Path.Combine(database.Paths.Data, "restore");
        Directory.CreateDirectory(staging);
        await File.WriteAllTextAsync(Path.Combine(staging, "database.db"), "yarım", Ct);

        Assert.False(RestoreFiles.ApplyDataFiles(database.Paths.Data));
        Assert.False(Directory.Exists(staging));

        await using var context = database.CreateContext();
        var stager = Stager(context, database);
        await File.WriteAllTextAsync(Path.Combine(database.Paths.Backups, "baska.zip"), "x", Ct);
        Assert.Null(stager.Resolve(database.Paths.Backups, "baska.zip"));
        Assert.Null(stager.Resolve(database.Paths.Backups, @"..\Data\mediamanager.db"));
        Assert.Null(stager.Resolve(database.Paths.Backups, "mm-backup-20260101-000000.zip"));
    }

    private static async Task<string> CreateBackupAsync(TestDatabase database, ServiceProvider services)
    {
        await using var context = database.CreateContext();
        var archiver = new BackupArchiver(context, database.Paths, services.GetRequiredService<BackupPasswordStore>(), services.GetRequiredService<IKeyManager>());
        var (path, result) = await archiver.CreateAsync(database.Paths.Backups, Now, Ct);
        Assert.True(result.Verified);
        return path;
    }

    /// <summary>Yedekteki DPAPI bloklarını bozarak anahtarları "başka makinenin" anahtarları haline getirir.</summary>
    private static async Task MakeKeysForeignAsync(string backupPath)
    {
        await using var zip = await ZipFile.OpenAsync(backupPath, ZipArchiveMode.Update, Ct);
        foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith("keys/", StringComparison.Ordinal)).ToList())
        {
            XElement key;
            await using (var read = await entry.OpenAsync(Ct))
            {
                key = await XElement.LoadAsync(read, LoadOptions.None, Ct);
            }

            foreach (var value in key.Descendants("value"))
            {
                value.Value = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            }

            var name = entry.FullName;
            entry.Delete();
            await using var write = await zip.CreateEntry(name).OpenAsync(Ct);
            await key.SaveAsync(write, SaveOptions.None, Ct);
        }
    }

    private static RestoreStager Stager(MediaDbContext context, TestDatabase database) =>
        new(context, database.Paths, new BackupArchiver(context, database.Paths, null!, null!), new FixedTimeProvider(Now), NullLoggerFactory.Instance);

    private static RestoreFinalizer Finalizer(MediaDbContext context, TestDatabase database, RecordingTwoFactor twoFactor, params Guid[] users) =>
        new(context, database.Paths, new FixedUserAccounts(users.Select(id => new UserAccountInfo(id, "u", "u", "User", true, null, null, false, Now, null)).ToArray()), twoFactor, new FixedTimeProvider(Now), NullLogger<RestoreFinalizer>.Instance);


    private static ServiceProvider DataProtection(TestDatabase database)
    {
        var services = new ServiceCollection();
        services.AddSingleton(database.Paths);
        services.AddDataProtection()
            .SetApplicationName(DataProtectionSetup.ApplicationName)
            .PersistKeysToFileSystem(new DirectoryInfo(DataProtectionSetup.KeysDirectory(database.Paths)))
            .ProtectKeysWithDpapi(protectToLocalMachine: true);
        services.AddSingleton<BackupPasswordStore>();
        return services.BuildServiceProvider();
    }

    private sealed class RecordingTwoFactor : ITwoFactorAccounts
    {
        public List<Guid> Disabled { get; } = [];

        public Task DisableAsync(Guid userId, CancellationToken cancellationToken)
        {
            Disabled.Add(userId);
            return Task.CompletedTask;
        }

        public Task<TwoFactorStatus> GetStatusAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string> GetOrCreateSetupKeyAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> EnableAsync(Guid userId, string code, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> GenerateRecoveryCodesAsync(Guid userId, int count, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task ForgetTrustedDevicesAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
