using System.Security.Cryptography;
using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Backup;
using Microsoft.AspNetCore.DataProtection;

namespace MediaManager.Infrastructure.Backup;

/// <summary>
/// Yedek parolası (İB 10.4, T1). Parola saklanmaz: paroladan türetilen anahtar Data Protection ile korunup veri dizinindeki
/// <c>backup-key.json</c> dosyasına yazılır; zamanlanmış yedekler de taşınabilir anahtarı bu sayede üretir.
/// </summary>
internal sealed class BackupPasswordStore(AppPaths paths, IDataProtectionProvider dataProtection) : IBackupPassword
{
    internal const string FileName = "backup-key.json";
    private const string Purpose = "MediaManager.Backup.PortableKey.v1";

    private string FilePath => Path.Combine(paths.Data, FileName);

    public BackupPasswordStatus Status() =>
        Read() is { } stored ? new BackupPasswordStatus(true, stored.SetAt) : new BackupPasswordStatus(false, null);

    public async Task SetAsync(string password, DateTime setAtUtc, CancellationToken cancellationToken)
    {
        var salt = RandomNumberGenerator.GetBytes(PortableKey.SaltSize);
        var key = PortableKey.DeriveKey(password, salt, PortableKey.Iterations);
        var stored = new StoredKey(salt, PortableKey.Iterations, Protector().Protect(key), setAtUtc);
        var temporary = FilePath + ".tmp";
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(stored), cancellationToken);
        File.Move(temporary, FilePath, overwrite: true);
    }

    public void Clear() => File.Delete(FilePath);

    /// <summary>Türetilmiş anahtar, tuz ve tekrar sayısı; parola belirlenmemişse <c>null</c>.</summary>
    internal (byte[] Key, byte[] Salt, int Iterations)? Load() =>
        Read() is { } stored ? (Protector().Unprotect(stored.ProtectedKey), stored.Salt, stored.Iterations) : null;

    private StoredKey? Read() => File.Exists(FilePath) ? JsonSerializer.Deserialize<StoredKey>(File.ReadAllText(FilePath)) : null;

    private IDataProtector Protector() => dataProtection.CreateProtector(Purpose);

    private sealed record StoredKey(byte[] Salt, int Iterations, byte[] ProtectedKey, DateTime SetAt);
}
