using System.Text.Json;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Users;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Application.Libraries;

/// <summary>Bir sağlık turunun özeti.</summary>
/// <param name="Checked">Denetlenen klasör sayısı.</param>
/// <param name="BecameAvailable">Yeniden bağlanan (ve taraması kuyruğa alınan) klasörler.</param>
/// <param name="BecameUnavailable">Çevrimdışı olan veya erişimi reddedilen klasörler.</param>
public sealed record SourceCheckSummary(int Checked, int BecameAvailable, int BecameUnavailable);

/// <summary>
/// Medya kaynaklarının sağlık denetimi (P0 §6 "Çevrimdışı medya kaynakları", Architecture §6.2). Arka plan servisi her
/// <see cref="CheckInterval"/> sürede bir <see cref="CheckAllAsync"/> çağırır.
/// <list type="bullet">
/// <item>Her klasör <see cref="ProbeTimeout"/> içinde yanıt vermezse (takılan ağ yolu) çevrimdışı sayılır.</item>
/// <item>Çevrimdışı klasörün kayıtları silinmez; yalnızca durumu değişir.</item>
/// <item>Çevrimdışı veya erişimsiz bir klasör yeniden çevrimiçi olunca kütüphanesi için tarama kuyruğa alınır. Tarayıcı
/// değişmeyen dosyalara dokunmadığı için bu artımlı bir taramadır.</item>
/// <item>Durum geçişleri loglanır ve etkin SuperAdmin/Admin hesaplarına bildirim kaydı yazılır; zil anında güncellenir (İB 9.3).</item>
/// </list>
/// </summary>
public sealed class SourceHealthService(
    IMediaDbContext db,
    IMediaFileSystem fileSystem,
    IJobQueue jobQueue,
    IUserAccounts accounts,
    IDbWriteGate writeGate,
    TimeProvider timeProvider,
    ILogger<SourceHealthService> logger,
    Notifications.NotificationNotifier? notifier = null)
{
    /// <summary>Phase 6 kabul kriteri 1: çıkarılan disk en geç bu sürede çevrimdışı görünür.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(60);

    public const string OfflineMessageKey = "Notification.SourceOffline";
    public const string AccessDeniedMessageKey = "Notification.SourceAccessDenied";
    public const string OnlineMessageKey = "Notification.SourceOnline";

    /// <summary>Tek bir klasör yoklamasının en uzun süresi (UNC yolları uzun süre takılabilir).</summary>
    public TimeSpan ProbeTimeout { get; init; } = SourceProbe.DefaultTimeout;

    public async Task<SourceCheckSummary> CheckAllAsync(CancellationToken cancellationToken)
    {
        var folders = await (
                from folder in db.LibraryFolders
                join library in db.MediaLibraries on folder.LibraryId equals library.Id
                select new { Folder = folder, LibraryName = library.Name })
            .ToListAsync(cancellationToken);

        List<Guid>? recipients = null;
        var librariesToScan = new HashSet<Guid>();
        int available = 0, unavailable = 0;
        foreach (var entry in folders)
        {
            var folder = entry.Folder;
            var previous = folder.Status;
            var current = await SourceProbe.ProbeAsync(fileSystem, folder.Path, ProbeTimeout, timeProvider, cancellationToken);
            var now = timeProvider.GetUtcNow().UtcDateTime;
            folder.UpdateStatus(current, now);
            if (current == previous || previous == SourceStatus.Unknown)
            {
                continue;
            }

            string messageKey;
            if (current == SourceStatus.Online)
            {
                available++;
                librariesToScan.Add(folder.LibraryId);
                messageKey = OnlineMessageKey;
                logger.LogInformation("Medya kaynağı yeniden bağlandı: {Folder}", folder.Path);
            }
            else
            {
                unavailable++;
                messageKey = current == SourceStatus.AccessDenied ? AccessDeniedMessageKey : OfflineMessageKey;
                logger.LogWarning("Medya kaynağına erişilemiyor ({Status}): {Folder}", current, folder.Path);
            }

            recipients ??= await AdministratorsAsync(cancellationToken);
            var args = JsonSerializer.Serialize(new[] { entry.LibraryName, folder.Path });
            db.Notifications.AddRange(recipients.Select(userId =>
                Notification.Create(userId, NotificationType.SourceStatusChanged, messageKey, args, $"libraries/{folder.LibraryId}", now)));
        }

        await using (await writeGate.AcquireAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        if (recipients is { Count: > 0 })
        {
            notifier?.Notify(recipients);
        }

        foreach (var libraryId in librariesToScan)
        {
            await jobQueue.EnqueueAsync(JobKind.LibraryScan, JobPriority.Normal, libraryId, requestedByUserId: null, cancellationToken);
        }

        return new SourceCheckSummary(folders.Count, available, unavailable);
    }

    private async Task<List<Guid>> AdministratorsAsync(CancellationToken cancellationToken) =>
        (await accounts.ListAsync(cancellationToken))
            .Where(user => user.IsActive && UserManagementPolicy.IsAdministrator(user.Role))
            .Select(user => user.Id)
            .ToList();
}
