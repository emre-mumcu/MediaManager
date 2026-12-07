using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Audit;
using MediaManager.Application.Backup;
using MediaManager.Application.Setup;
using MediaManager.Application.Users;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Application.Storage;

/// <summary>
/// Veri kökünün seçilmesi (ADR-0037): ilk kurulumda (yalnızca sunucu bilgisayarından) veya kurulumdan sonra SuperAdmin tarafından.
/// Veriler taşınmaz; seçilen klasör kaydedilir ve uygulama yeniden başlar. Seçilen klasör boşsa yeni kurulum olarak, içinde MediaManager
/// verisi varsa o veriyle açılır. Yapılandırmada açıkça verilen kök arayüzden değiştirilemez.
/// </summary>
public sealed class DataRootService(
    DataRootLocation location,
    IDataRootStore store,
    IMediaDbContext db,
    IUserAccounts accounts,
    ICurrentUser currentUser,
    SetupService setup,
    IMaintenanceMode maintenance,
    IApplicationRestarter restarter,
    TimeProvider timeProvider,
    ILogger<DataRootService> logger)
{
    /// <summary>Yanıtın (bakım sayfasına yönlendirme) gönderilebilmesi için yeniden başlatmadan önce beklenen süre.</summary>
    internal static readonly TimeSpan RestartDelay = TimeSpan.FromSeconds(1);

    public DataRootLocation Location => location;

    /// <summary>Şu anki kök, varsayılan kök ve daha önce seçilen kökler (tekrarsız).</summary>
    public IReadOnlyList<DataRootCandidate> Candidates()
    {
        var paths = new List<string> { location.CurrentRoot };
        foreach (var path in store.History().Append(location.DefaultRoot))
        {
            if (!paths.Any(known => FolderPaths.AreSame(known, path)))
            {
                paths.Add(path);
            }
        }

        return paths.Select(path => new DataRootCandidate(path, store.Inspect(path), FolderPaths.AreSame(path, location.CurrentRoot))).ToList();
    }

    /// <summary>Klasör gezgini; yol boş veya mutlak değilse sürücüler.</summary>
    public FolderListing Browse(string? path) =>
        store.Browse(string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ? null : path.Trim());

    public async Task<bool> CanChangeAsync(CancellationToken cancellationToken) =>
        !location.IsLocked && (await accounts.FindAsync(currentUser.UserId, cancellationToken))?.Role == AppRoles.SuperAdmin;

    /// <summary>Kurulumdan sonra kökü değiştirir (yalnızca SuperAdmin; verilerin taşınmadığı onaylanmalıdır).</summary>
    public async Task<DataRootError?> ChangeAsync(string? path, bool confirmed, CancellationToken cancellationToken)
    {
        if (location.IsLocked)
        {
            return DataRootError.Locked;
        }

        if (!await CanChangeAsync(cancellationToken))
        {
            return DataRootError.Forbidden;
        }

        if (!confirmed)
        {
            return DataRootError.ConfirmationRequired;
        }

        var (target, error) = await ValidateAndPrepareAsync(path, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        db.AuditLog.Add(AuditEntry.Create(
            AuditActor.User, AuditActions.DataRootChanged, timeProvider.GetUtcNow().UtcDateTime, currentUser.UserId, "DataRoot", null,
            detailsJson: JsonSerializer.Serialize(new { From = location.CurrentRoot, To = target })));
        await db.SaveChangesAsync(cancellationToken);
        Apply(target!);
        return null;
    }

    /// <summary>
    /// İlk kurulumda kökü değiştirir. Çağıran, isteğin sunucu bilgisayarından geldiğini doğrular (kurulum sihirbazının kuralı).
    /// </summary>
    public async Task<DataRootError?> ChangeDuringSetupAsync(string? path, CancellationToken cancellationToken)
    {
        if (location.IsLocked)
        {
            return DataRootError.Locked;
        }

        if (await setup.IsCompletedAsync(cancellationToken))
        {
            return DataRootError.SetupCompleted;
        }

        var (target, error) = await ValidateAndPrepareAsync(path, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        Apply(target!);
        return null;
    }

    private async Task<(string? Target, DataRootError? Error)> ValidateAndPrepareAsync(string? path, CancellationToken cancellationToken)
    {
        var trimmed = path?.Trim();
        if (string.IsNullOrEmpty(trimmed) || !Path.IsPathFullyQualified(trimmed))
        {
            return (null, DataRootError.NotAbsolute);
        }

        if (store.IsNetworkPath(trimmed))
        {
            return (null, DataRootError.NetworkPath);
        }

        var target = FolderPaths.Normalize(trimmed);
        if (FolderPaths.AreSame(target, location.CurrentRoot))
        {
            return (null, DataRootError.SameAsCurrent);
        }

        var libraryFolders = await db.LibraryFolders.AsNoTracking().Select(folder => folder.Path).ToListAsync(cancellationToken);
        if (libraryFolders.Any(folder => FolderPaths.Overlap(folder, target)))
        {
            return (null, DataRootError.OverlapsLibrary);
        }

        var content = store.Inspect(target);
        if (content == DataRootContent.Other)
        {
            return (null, DataRootError.NotEmpty);
        }

        // İçinde veri olan klasörün izinleri olduğu gibi kalır; yeni veya boş klasör yalnızca uygulamaya ve yöneticilere açılır.
        return store.TryPrepare(target, restrictPermissions: content is DataRootContent.Missing or DataRootContent.Empty)
            ? (target, null)
            : (null, DataRootError.NotWritable);
    }

    private void Apply(string target)
    {
        store.Select(target);
        logger.LogWarning("Veri kökü değiştirildi: {From} → {To}. Uygulama yeniden başlatılıyor", location.CurrentRoot, target);
        maintenance.Enter();
        _ = RestartLaterAsync();
    }

    private async Task RestartLaterAsync()
    {
        await Task.Delay(RestartDelay, timeProvider);
        restarter.Restart();
    }
}
