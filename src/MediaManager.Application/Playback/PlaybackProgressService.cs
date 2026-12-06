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
/// <param name="Episode">Bölümse dizi ve sezon/bölüm bilgisi; değilse <c>null</c>.</param>
public sealed record ContinueWatchingItem(
    Guid ItemId, string Title, int? Year, int? ThumbVersion, TimeSpan Position, int ProgressPercent, TimeSpan? Duration, bool IsOffline,
    EpisodeRef? Episode = null);

/// <summary>Bir bölümün dizideki yeri; kartlarda "Dizi · S01 · B02" etiketi için.</summary>
public sealed record EpisodeRef(Guid SeriesId, string SeriesTitle, int SeasonNumber, int? Number, int? NumberEnd, DateOnly? AirDate);

/// <summary>"Sıradaki" önerisinin türü (dizi sayfasındaki düğme).</summary>
public enum NextEpisodeKind
{
    /// <summary>Dizinin hiçbir bölümü izlenmedi.</summary>
    Start,

    /// <summary>Yarıda bırakılan bölüm.</summary>
    Resume,

    /// <summary>İzlenmemiş ilk bölüm.</summary>
    Next,
}

/// <summary>Önerilen bölüm.</summary>
public sealed record NextEpisode(Guid EpisodeId, string Title, EpisodeRef Episode, int? ThumbVersion, bool IsOffline, NextEpisodeKind Kind);

/// <summary>Bir öğenin kullanıcıya özel oynatma durumu.</summary>
public sealed record PlaybackState(TimeSpan ResumePosition, bool IsPlayed, int PlayCount, bool IsFavorite = false, bool InWatchlist = false);

/// <summary>
/// İzleme ilerlemesi (P0 §7, ADR-0012). Süre her zaman analiz sonucundan (veritabanı) alınır; istemcinin bildirdiği
/// süreye güvenilmez. Yalnızca kullanıcıya görünen öğeler (ADR-0015) raporlanabilir ve "Devam Et" şeridinde listelenir.
/// </summary>
public sealed class PlaybackProgressService(
    IMediaDbContext db,
    ICurrentUser currentUser,
    IOptionsMonitor<PlaybackOptions> options,
    TimeProvider timeProvider,
    MediaAccess access,
    PlaybackMonitor? monitor = null)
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
        monitor?.Touch(userId, fileId);
        var data = await db.UserItemData.SingleOrDefaultAsync(d => d.UserId == userId && d.MediaItemId == file.MediaItemId, cancellationToken);
        if (data is null)
        {
            data = new UserItemData(userId, file.MediaItemId);
            db.UserItemData.Add(data);
        }

        var outcome = data.ReportProgress(position, TimeSpan.FromTicks(durationTicks), options.CurrentValue.ToThresholds(), timeProvider.GetUtcNow().UtcDateTime);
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
            : new PlaybackState(TimeSpan.FromTicks(data.PositionTicks), data.IsPlayed, data.PlayCount, data.IsFavorite, data.InWatchlist);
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

        var episodes = await EpisodeRefsAsync(rows.Select(row => row.Id).ToList(), cancellationToken);
        return rows
            .Select(row => new ContinueWatchingItem(
                row.Id,
                row.Title,
                row.Year,
                row.Thumb,
                TimeSpan.FromTicks(row.PositionTicks),
                row.Duration is > 0 ? (int)Math.Clamp(Math.Round(100.0 * row.PositionTicks / row.Duration.Value), 0, 100) : 0,
                row.Duration is { } ticks ? TimeSpan.FromTicks(ticks) : null,
                row.IsOffline,
                episodes.GetValueOrDefault(row.Id)))
            .ToList();
    }

    /// <summary>
    /// "Sıradaki" şeridi (P0 §7, Database-Design §5): kullanıcının izlemeye başladığı her dizide izlenmemiş ilk bölüm (sezon ve
    /// bölüm sırasıyla; özel bölümler hariç). Yarıda bırakılan bölüm "Devam Et"te olduğu için burada gösterilmez; bütün bölümleri
    /// izlenmiş dizi listelenmez. En son izlenen dizi önce.
    /// </summary>
    public async Task<IReadOnlyList<NextEpisode>> GetNextUpAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        var items = await access.ItemsAsync(cancellationToken);
        var recentSeries = await (
                from data in db.UserItemData.AsNoTracking()
                where data.UserId == userId && (data.IsPlayed || data.PositionTicks > 0)
                join episode in items on data.MediaItemId equals episode.Id
                where episode.Kind == MediaItemKind.Episode && episode.SeriesId != null
                group data by episode.SeriesId into series
                orderby series.Max(d => d.LastPlayedAt) descending
                select series.Key!.Value)
            .Take(ContinueWatchingLimit)
            .ToListAsync(cancellationToken);

        var result = new List<NextEpisode>();
        foreach (var seriesId in recentSeries)
        {
            if (await FindNextAsync(seriesId, items, cancellationToken) is { Kind: NextEpisodeKind.Next } next)
            {
                result.Add(next);
            }
        }

        return result;
    }

    /// <summary>
    /// Dizi sayfasındaki oynatma düğmesi: yarıda bırakılan bölüm (en son izlenen), yoksa izlenmemiş ilk bölüm (özel bölümler
    /// hariç). Bütün bölümler izlendiyse <see langword="null"/>.
    /// </summary>
    public async Task<NextEpisode?> GetNextEpisodeAsync(Guid seriesId, CancellationToken cancellationToken) =>
        await FindNextAsync(seriesId, await access.ItemsAsync(cancellationToken), cancellationToken);

    /// <summary>
    /// Oynatıcıdaki "Sıradaki bölüm" (İB 7.7): sezon ve bölüm sırasıyla bu bölümden sonraki bölüm, izlenip izlenmediğine bakılmaz.
    /// Özel bölümler hariç; özel bölümde veya son bölümde <see langword="null"/>. Çevrimdışı bölüm atlanmaz, kart durumu gösterir.
    /// </summary>
    public async Task<NextEpisode?> GetFollowingEpisodeAsync(Guid episodeId, CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        var current = await items.Where(i => i.Id == episodeId && i.Kind == MediaItemKind.Episode)
            .Select(i => new { i.SeriesId })
            .SingleOrDefaultAsync(cancellationToken);
        if (current?.SeriesId is not { } seriesId)
        {
            return null;
        }

        var episodes = await (
                from episode in items
                where episode.SeriesId == seriesId && episode.Kind == MediaItemKind.Episode
                join season in db.MediaItems on episode.ParentId equals season.Id
                where season.IndexNumber != Season.Specials
                select new
                {
                    episode.Id,
                    episode.Title,
                    episode.IndexNumber,
                    episode.IndexNumberEnd,
                    episode.PremiereDate,
                    SeasonNumber = season.IndexNumber ?? 0,
                    SeriesTitle = db.MediaItems.Where(s => s.Id == seriesId).Select(s => s.Title).FirstOrDefault(),
                    Thumb = db.Artworks.Where(a => a.MediaItemId == episode.Id && a.Type == ArtworkType.Thumb).Select(a => (int?)a.Version).FirstOrDefault(),
                    IsOffline = !episode.Files.Any(file => file.State == MediaFileState.Present
                        && db.LibraryFolders.Any(folder => folder.Id == file.LibraryFolderId && folder.Status == SourceStatus.Online)),
                })
            .ToListAsync(cancellationToken);
        var ordered = episodes
            .OrderBy(e => e.SeasonNumber).ThenBy(e => e.IndexNumber ?? int.MaxValue).ThenBy(e => e.PremiereDate).ThenBy(e => e.Id)
            .ToList();
        var position = ordered.FindIndex(e => e.Id == episodeId);
        if (position < 0 || position + 1 >= ordered.Count)
        {
            return null;
        }

        var next = ordered[position + 1];
        return new NextEpisode(
            next.Id,
            next.Title,
            new EpisodeRef(seriesId, next.SeriesTitle ?? string.Empty, next.SeasonNumber, next.IndexNumber, next.IndexNumberEnd, next.PremiereDate),
            next.Thumb,
            next.IsOffline,
            NextEpisodeKind.Next);
    }

    private async Task<NextEpisode?> FindNextAsync(Guid seriesId, IQueryable<MediaItem> items, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        var episodes = await (
                from episode in items
                where episode.SeriesId == seriesId && episode.Kind == MediaItemKind.Episode
                join season in db.MediaItems on episode.ParentId equals season.Id
                where season.IndexNumber != Season.Specials
                select new
                {
                    episode.Id,
                    episode.Title,
                    episode.IndexNumber,
                    episode.IndexNumberEnd,
                    episode.PremiereDate,
                    SeasonNumber = season.IndexNumber ?? 0,
                    SeriesTitle = db.MediaItems.Where(s => s.Id == seriesId).Select(s => s.Title).FirstOrDefault(),
                    Data = db.UserItemData.Where(d => d.UserId == userId && d.MediaItemId == episode.Id)
                        .Select(d => new { d.IsPlayed, d.PositionTicks, d.LastPlayedAt }).FirstOrDefault(),
                    Thumb = db.Artworks.Where(a => a.MediaItemId == episode.Id && a.Type == ArtworkType.Thumb).Select(a => (int?)a.Version).FirstOrDefault(),
                    IsOffline = !episode.Files.Any(file => file.State == MediaFileState.Present
                        && db.LibraryFolders.Any(folder => folder.Id == file.LibraryFolderId && folder.Status == SourceStatus.Online)),
                })
            .ToListAsync(cancellationToken);
        var ordered = episodes
            .OrderBy(e => e.SeasonNumber).ThenBy(e => e.IndexNumber ?? int.MaxValue).ThenBy(e => e.PremiereDate)
            .ToList();

        var inProgress = ordered.Where(e => e.Data is { IsPlayed: false, PositionTicks: > 0 }).MaxBy(e => e.Data!.LastPlayedAt);
        var target = inProgress ?? ordered.FirstOrDefault(e => e.Data is not { IsPlayed: true });
        if (target is null)
        {
            return null;
        }

        var kind = inProgress is not null ? NextEpisodeKind.Resume
            : ordered.Any(e => e.Data is not null && (e.Data.IsPlayed || e.Data.PositionTicks > 0)) ? NextEpisodeKind.Next
            : NextEpisodeKind.Start;
        return new NextEpisode(
            target.Id,
            target.Title,
            new EpisodeRef(seriesId, target.SeriesTitle ?? string.Empty, target.SeasonNumber, target.IndexNumber, target.IndexNumberEnd, target.PremiereDate),
            target.Thumb,
            target.IsOffline,
            kind);
    }

    /// <summary>Verilen öğelerden bölüm olanların dizideki yeri.</summary>
    private async Task<Dictionary<Guid, EpisodeRef>> EpisodeRefsAsync(List<Guid> itemIds, CancellationToken cancellationToken) =>
        await (
                from episode in db.MediaItems.AsNoTracking()
                where itemIds.Contains(episode.Id) && episode.Kind == MediaItemKind.Episode
                join season in db.MediaItems on episode.ParentId equals season.Id
                join series in db.MediaItems on episode.SeriesId equals series.Id
                select new { episode.Id, Ref = new EpisodeRef(series.Id, series.Title, season.IndexNumber ?? 0, episode.IndexNumber, episode.IndexNumberEnd, episode.PremiereDate) })
            .ToDictionaryAsync(x => x.Id, x => x.Ref, cancellationToken);
}
