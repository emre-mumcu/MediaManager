using MediaManager.Application.Abstractions;
using MediaManager.Application.Security;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Playback;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MediaManager.Application.Playback;

/// <summary>"Devam Et" kartı.</summary>
/// <param name="ItemId">Medya öğesi.</param>
/// <param name="Title">Başlık.</param>
/// <param name="Year">Yıl.</param>
/// <param name="ThumbVersion">Yatay görsel sürümü (<c>/api/img/.../thumb?v=</c>); yoksa <c>null</c>.</param>
/// <param name="Position">Kaldığı yer.</param>
/// <param name="ProgressPercent">İzlenen yüzde (0–100).</param>
/// <param name="Duration">Analiz edilen süre (en uzun dosya); bilinmiyorsa <c>null</c>.</param>
/// <param name="IsOffline">Oynatılabilir dosyası şu an yok (kaynak bağlı değil; ADR-0028 D6).</param>
public sealed record ContinueWatchingItem(Guid ItemId, string Title, int? Year, int? ThumbVersion, TimeSpan Position, int ProgressPercent, TimeSpan? Duration, bool IsOffline);

/// <summary>Bir öğenin kullanıcıya özel oynatma durumu.</summary>
public sealed record PlaybackState(TimeSpan ResumePosition, bool IsPlayed, int PlayCount);

/// <summary>
/// İzleme ilerlemesi (P0 §7, ADR-0012). Süre her zaman analiz sonucundan (veritabanı) alınır; istemcinin bildirdiği
/// süreye güvenilmez. Yalnızca kullanıcıya görünen öğeler (ADR-0015) raporlanabilir ve "Devam Et" şeridinde listelenir.
/// </summary>
public sealed class PlaybackProgressService(
    IMediaDbContext db,
    ICurrentUser currentUser,
    IOptions<PlaybackOptions> options,
    TimeProvider timeProvider,
    MediaAccess access)
{
    internal const int ContinueWatchingLimit = 20;

    /// <returns>Dosya bulunamazsa <c>null</c>; aksi halde sonuç.</returns>
    public async Task<ProgressOutcome?> ReportAsync(Guid fileId, TimeSpan position, CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        var file = await db.MediaFiles.AsNoTracking()
            .Where(f => f.Id == fileId && items.Any(item => item.Id == f.MediaItemId))
            .Select(f => new { f.MediaItemId, f.DurationTicks })
            .SingleOrDefaultAsync(cancellationToken);
        if (file is null)
        {
            return null;
        }

        if (file.DurationTicks is not { } durationTicks)
        {
            // Analiz edilmemiş dosyada oran hesaplanamaz.
            return ProgressOutcome.Ignored;
        }

        var userId = currentUser.UserId;
        var data = await db.UserItemData.SingleOrDefaultAsync(d => d.UserId == userId && d.MediaItemId == file.MediaItemId, cancellationToken);
        if (data is null)
        {
            data = new UserItemData(userId, file.MediaItemId);
            db.UserItemData.Add(data);
        }

        var outcome = data.ReportProgress(position, TimeSpan.FromTicks(durationTicks), options.Value.ToThresholds(), timeProvider.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(cancellationToken);
        return outcome;
    }

    public async Task<PlaybackState> GetStateAsync(Guid itemId, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        var data = await db.UserItemData.AsNoTracking()
            .SingleOrDefaultAsync(d => d.UserId == userId && d.MediaItemId == itemId, cancellationToken);
        return data is null
            ? new PlaybackState(TimeSpan.Zero, false, 0)
            : new PlaybackState(TimeSpan.FromTicks(data.PositionTicks), data.IsPlayed, data.PlayCount);
    }

    /// <summary>Yarıda bırakılan öğeler, en son izlenen önce (IX_UserItemData_ContinueWatching).</summary>
    public async Task<IReadOnlyList<ContinueWatchingItem>> GetContinueWatchingAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        var items = await access.ItemsAsync(cancellationToken);
        var rows = await (
                from data in db.UserItemData.AsNoTracking()
                where data.UserId == userId && data.PositionTicks > 0 && !data.IsPlayed
                join item in items on data.MediaItemId equals item.Id
                orderby data.LastPlayedAt descending
                select new
                {
                    item.Id,
                    item.Title,
                    item.Year,
                    data.PositionTicks,
                    Duration = item.Files.Max(f => f.DurationTicks),
                    Thumb = db.Artworks.Where(a => a.MediaItemId == item.Id && a.Type == ArtworkType.Thumb).Select(a => (int?)a.Version).FirstOrDefault(),
                    IsOffline = !item.Files.Any(file => file.State == MediaFileState.Present
                        && db.LibraryFolders.Any(folder => folder.Id == file.LibraryFolderId && folder.Status == SourceStatus.Online)),
                })
            .Take(ContinueWatchingLimit)
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new ContinueWatchingItem(
                row.Id,
                row.Title,
                row.Year,
                row.Thumb,
                TimeSpan.FromTicks(row.PositionTicks),
                row.Duration is > 0 ? (int)Math.Clamp(Math.Round(100.0 * row.PositionTicks / row.Duration.Value), 0, 100) : 0,
                row.Duration is { } ticks ? TimeSpan.FromTicks(ticks) : null,
                row.IsOffline))
            .ToList();
    }
}
