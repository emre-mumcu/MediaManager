using MediaManager.Application.Abstractions;
using MediaManager.Application.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MediaManager.Application.Backup;

/// <summary>Geri yüklenebilir yedek dosyası (yedek dizinindeki <c>mm-backup-*.zip</c>).</summary>
public sealed record RestorableBackup(string FileName, DateTime ModifiedAtUtc, long SizeBytes);

/// <summary>Yedeğin geri yüklemeye uygunluğu.</summary>
/// <param name="Intact">Zip ve veritabanı doğrulandı.</param>
/// <param name="KnownSchema">Yedeğin şeması bu sürümün bildiği bir migration (daha yeni sürümün yedeği değil).</param>
/// <param name="HasPortableKey">Yedekte taşınabilir anahtar var.</param>
/// <param name="LocalKeysUsable">Yedekteki anahtarlar bu makinenin DPAPI'siyle çözülebiliyor (aynı makine).</param>
/// <param name="PasswordAccepted">Verilen yedek parolası taşınabilir anahtarı çözdü.</param>
public sealed record RestoreInspection(bool Intact, bool KnownSchema, bool HasPortableKey, bool LocalKeysUsable, bool PasswordAccepted)
{
    /// <summary>Anahtarlar geri getirilemiyor: bütün kullanıcıların 2FA'sı sıfırlanacak (Risks.md S8).</summary>
    public bool ResetsTwoFactor => !LocalKeysUsable && !(HasPortableKey && PasswordAccepted);
}

/// <summary>Hazırlanacak geri yükleme.</summary>
public sealed record RestoreRequest(string BackupPath, string? Password, Guid UserId);

/// <summary>
/// Geri yüklemeyi hazırlar (Infrastructure, ADR-0036): yedek açılıp veri dizinindeki hazırlık klasörüne çıkarılır, anahtarlar gerekirse
/// taşınabilir anahtardan bu makine için yeniden korunur. Dosyalar uygulama yeniden başlarken, veritabanı açılmadan yerine konur.
/// </summary>
public interface IRestoreStager
{
    IReadOnlyList<RestorableBackup> List(string directory);

    /// <summary>Ad kalıba uyuyor ve dosya dizinde varsa tam yolu; değilse <c>null</c>. İstemci yol göndermez.</summary>
    string? Resolve(string directory, string fileName);

    Task<RestoreInspection> InspectAsync(string path, string? password, CancellationToken cancellationToken);

    Task StageAsync(RestoreRequest request, string? preRestoreBackupPath, CancellationToken cancellationToken);
}

/// <summary>Bakım modu: açıkken bütün istekler bakım sayfasını görür (Architecture §6.10).</summary>
public interface IMaintenanceMode
{
    bool IsActive { get; }

    void Enter();

    void Exit();
}

/// <summary>Uygulamayı yeniden başlatır (Web: konsolda yeni süreç, serviste hizmet kurtarma ayarı).</summary>
public interface IApplicationRestarter
{
    void Restart();
}

public enum RestoreError
{
    Forbidden,
    NotFound,
    Corrupt,
    NewerVersion,
    WrongPassword,
    ConfirmationRequired,
    Busy,
}

/// <summary>
/// Geri yükleme (İB 10.5, P0 §14). Yalnızca SuperAdmin. Doğrulamadan sonra bakım modu açılır; arka planda geri yükleme öncesi yedek alınır,
/// yedek hazırlanır ve uygulama yeniden başlatılır. Anahtarlar geri getirilemiyorsa (başka makine, parola yok) kullanıcının açık onayı istenir.
/// </summary>
public sealed class RestoreService(
    IRestoreStager stager,
    BackupService backups,
    RestoreCoordinator coordinator,
    IUserAccounts accounts,
    ICurrentUser currentUser)
{
    public IReadOnlyList<RestorableBackup> List() => stager.List(backups.Directory);

    public async Task<bool> CanRestoreAsync(CancellationToken cancellationToken) =>
        (await accounts.FindAsync(currentUser.UserId, cancellationToken))?.Role == AppRoles.SuperAdmin;

    public async Task<RestoreError?> StartAsync(string fileName, string? password, bool confirmTwoFactorReset, CancellationToken cancellationToken)
    {
        if (!await CanRestoreAsync(cancellationToken))
        {
            return RestoreError.Forbidden;
        }

        if (stager.Resolve(backups.Directory, fileName) is not { } path)
        {
            return RestoreError.NotFound;
        }

        password = string.IsNullOrEmpty(password) ? null : password;
        var inspection = await stager.InspectAsync(path, password, cancellationToken);
        if (!inspection.Intact)
        {
            return RestoreError.Corrupt;
        }

        if (!inspection.KnownSchema)
        {
            return RestoreError.NewerVersion;
        }

        if (password is not null && inspection.HasPortableKey && !inspection.PasswordAccepted)
        {
            return RestoreError.WrongPassword;
        }

        if (inspection.ResetsTwoFactor && !confirmTwoFactorReset)
        {
            return RestoreError.ConfirmationRequired;
        }

        var accepted = inspection.HasPortableKey && inspection.PasswordAccepted ? password : null;
        return coordinator.TryStart(new RestoreRequest(path, accepted, currentUser.UserId)) ? null : RestoreError.Busy;
    }
}

/// <summary>
/// Geri yüklemeyi arka planda yürütür (tek seferde bir tane): bakım modu → geri yükleme öncesi yedek → hazırlık → yeniden başlatma.
/// Hata olursa bakım modu kapanır ve uygulama çalışmaya devam eder.
/// </summary>
public sealed class RestoreCoordinator(
    IServiceScopeFactory scopes, IMaintenanceMode maintenance, IApplicationRestarter restarter, ILogger<RestoreCoordinator> logger)
{
    private int _running;

    /// <summary>Son geri yükleme denemesinin hatası (ekranda gösterilir).</summary>
    public string? LastError { get; private set; }

    /// <summary>Çalışan geri yükleme (testler bekler).</summary>
    public Task? Current { get; private set; }

    public bool TryStart(RestoreRequest request)
    {
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
        {
            return false;
        }

        LastError = null;
        maintenance.Enter();
        Current = Task.Run(() => RunAsync(request));
        return true;
    }

    private async Task RunAsync(RestoreRequest request)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var preRestore = await scope.ServiceProvider.GetRequiredService<BackupService>()
                .RunAsync(Domain.Operations.BackupKind.PreRestore, request.UserId, null, CancellationToken.None);
            await scope.ServiceProvider.GetRequiredService<IRestoreStager>().StageAsync(request, preRestore.FilePath, CancellationToken.None);
            logger.LogWarning("Geri yükleme hazırlandı ({Backup}); uygulama yeniden başlatılıyor", Path.GetFileName(request.BackupPath));
            restarter.Restart();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Geri yükleme hazırlanamadı");
            LastError = exception.Message;
            maintenance.Exit();
            Interlocked.Exchange(ref _running, 0);
        }
    }
}
