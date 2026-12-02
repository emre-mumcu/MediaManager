using System.Collections.Concurrent;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Security;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Playback;

/// <summary>Bellekteki oynatma kaydı: kim, hangi dosya, karar ve gerekçeler, video işlemi, ne zaman başladı ve en son ne zaman sinyal geldi.</summary>
public sealed record ActivePlayback(
    Guid UserId, Guid ItemId, Guid FileId, PlaybackMethod Method, IReadOnlyList<PlaybackReason> Reasons, string? Video, DateTimeOffset StartedAt,
    DateTimeOffset LastSeen);

/// <summary>Aktif yayınlar görünümündeki satır (İB 7.8).</summary>
public sealed record ActiveStream(
    string UserName, Guid ItemId, string Title, PlaybackMethod Method, IReadOnlyList<PlaybackReason> Reasons, string? Video, DateTimeOffset StartedAt,
    DateTimeOffset LastSeen);

/// <summary>
/// Aktif yayınlar (İB 7.8, Roadmap 7.8 "basit"): oynatma başlangıcı (<see cref="PlaybackStartService"/>) kaydı açar, ilerleme raporu
/// (<see cref="PlaybackProgressService"/>, 10 sn'de bir) canlı tutar; <see cref="ActiveWindow"/> süresince sinyal gelmeyen kayıt düşer.
/// DirectPlay'in sunucu oturumu olmadığı için kayıt bellekte tutulur; sunucu yeniden başlayınca boşalır. Yalnızca kütüphane yöneticileri
/// görür.
/// </summary>
public sealed class PlaybackMonitor(TimeProvider timeProvider)
{
    public static readonly TimeSpan ActiveWindow = TimeSpan.FromSeconds(60);

    private readonly ConcurrentDictionary<(Guid UserId, Guid FileId), ActivePlayback> _playbacks = new();

    public void Started(Guid userId, Guid itemId, Guid fileId, PlaybackDecision decision, string? video)
    {
        var now = timeProvider.GetUtcNow();
        _playbacks[(userId, fileId)] = new ActivePlayback(userId, itemId, fileId, decision.Method, decision.Reasons, video, now, now);
    }

    /// <summary>İlerleme raporu: kayıt varsa canlı tutar (başlangıcı olmayan rapor yok sayılır, ör. JavaScript'siz oynatma).</summary>
    public void Touch(Guid userId, Guid fileId)
    {
        if (_playbacks.TryGetValue((userId, fileId), out var playback))
        {
            _playbacks[(userId, fileId)] = playback with { LastSeen = timeProvider.GetUtcNow() };
        }
    }

    /// <summary>Etkin kayıtlar; süresi dolanlar silinir.</summary>
    public IReadOnlyList<ActivePlayback> Active()
    {
        var limit = timeProvider.GetUtcNow() - ActiveWindow;
        foreach (var stale in _playbacks.Where(entry => entry.Value.LastSeen < limit).ToList())
        {
            _playbacks.TryRemove(stale);
        }

        return _playbacks.Values.OrderBy(p => p.StartedAt).ToList();
    }
}

/// <summary>Aktif yayınlar sayfasının sorgusu: kayıtları kullanıcı adı ve içerik başlığıyla birleştirir (yalnızca yöneticiler).</summary>
public sealed class ActiveStreamsService(PlaybackMonitor monitor, IMediaDbContext db, IUserAccounts accounts, MediaAccess access)
{
    /// <returns>Yönetici değilse <see langword="null"/>.</returns>
    public async Task<IReadOnlyList<ActiveStream>?> ListAsync(CancellationToken cancellationToken)
    {
        if (!(await access.GetContextAsync(cancellationToken)).CanManageLibraries)
        {
            return null;
        }

        var active = monitor.Active();
        var itemIds = active.Select(p => p.ItemId).Distinct().ToList();
        var titles = await db.MediaItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Title, cancellationToken);
        var rows = new List<ActiveStream>();
        foreach (var playback in active)
        {
            var user = await accounts.FindAsync(playback.UserId, cancellationToken);
            rows.Add(new ActiveStream(
                user?.DisplayName ?? playback.UserId.ToString(),
                playback.ItemId,
                titles.GetValueOrDefault(playback.ItemId) ?? string.Empty,
                playback.Method,
                playback.Reasons,
                playback.Video,
                playback.StartedAt,
                playback.LastSeen));
        }

        return rows;
    }
}
