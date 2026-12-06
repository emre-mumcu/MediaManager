namespace MediaManager.Application.Backup;

/// <summary>Yazılan yedeğin bilgisi.</summary>
public sealed record BackupArchiveResult(long SizeBytes, bool Verified, bool HasPortableKey);

/// <summary>
/// Yedek dosyasını üretir ve doğrular (Infrastructure, Architecture §6.10): <c>VACUUM INTO</c> ile veritabanı anlık görüntüsü,
/// <c>appsettings.Local.json</c>, Data Protection anahtarları, yüklenen görseller ve (parola belirlenmişse) taşınabilir anahtar tek zip'e yazılır.
/// </summary>
public interface IBackupArchiver
{
    /// <summary>Varsayılan yedek dizini (veri dizinindeki <c>Backups</c>).</summary>
    string DefaultDirectory { get; }

    /// <summary>Yedeği <paramref name="directory"/> içine yazar; başarısızlıkta yarım dosya bırakmaz ve istisna fırlatır.</summary>
    Task<(string Path, BackupArchiveResult Result)> CreateAsync(string directory, DateTime createdAtUtc, CancellationToken cancellationToken);

    /// <summary>Zip ve içindeki veritabanı okunabiliyor ve <c>PRAGMA integrity_check</c> "ok" dönüyorsa <c>true</c>.</summary>
    Task<bool> VerifyAsync(string path, CancellationToken cancellationToken);

    /// <summary>Saklama politikası: yedek dosyasını siler (yoksa bir şey yapmaz).</summary>
    void Delete(string path);
}

/// <summary>Yedek parolasının durumu. Parolanın kendisi saklanmaz.</summary>
public sealed record BackupPasswordStatus(bool IsSet, DateTime? SetAt);

/// <summary>
/// Yedek parolası (Risks.md S8, karar T1). Paroladan PBKDF2 ile türetilen anahtar Data Protection ile korunarak saklanır; yedeklere
/// bu anahtarla AES-GCM şifreli taşınabilir anahtar kopyası eklenir.
/// </summary>
public interface IBackupPassword
{
    BackupPasswordStatus Status();

    Task SetAsync(string password, DateTime setAtUtc, CancellationToken cancellationToken);

    void Clear();
}
