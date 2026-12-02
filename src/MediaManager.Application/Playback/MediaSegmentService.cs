using MediaManager.Application.Abstractions;
using MediaManager.Application.Security;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Playback;

public enum SegmentEditError
{
    NotFound,
    Forbidden,

    /// <summary>Başlangıç bitişten önce değil veya bitiş dosya süresini aşıyor.</summary>
    Invalid,
}

/// <summary>İşaretleme sonucu; <c>Affected</c> güncellenen dosya sayısıdır (sezona uygulamada birden çok).</summary>
public sealed record SegmentEditResult(SegmentEditError? Error, int Affected = 0)
{
    public bool Succeeded => Error is null;
}

/// <summary>
/// Intro/outro/özet işaretleme (P0 §7 "ilk sürümde elle", İB 7.7). Yetki metadata düzenlemeyle aynıdır (Architecture §5.5 K2); dosyanın
/// öğesi kullanıcıya görünmelidir (ADR-0015). Bölümde "sezona uygula" aynı zamanları sezonun bu türden işareti olmayan, yeterince uzun
/// bölümlerine de yazar (dizi introları çoğunlukla aynı yerdedir); mevcut işaretlere dokunulmaz.
/// </summary>
public sealed class MediaSegmentService(IMediaDbContext db, MediaAccess access)
{
    public async Task<SegmentEditResult> SaveAsync(
        Guid fileId, MediaSegmentType type, TimeSpan start, TimeSpan end, bool applyToSeason, CancellationToken cancellationToken)
    {
        if (await FindAsync(fileId, cancellationToken) is not { } file)
        {
            return new SegmentEditResult(SegmentEditError.NotFound);
        }

        if (!(await access.GetContextAsync(cancellationToken)).CanEditMetadata)
        {
            return new SegmentEditResult(SegmentEditError.Forbidden);
        }

        if (start < TimeSpan.Zero || end <= start || (file.DurationTicks is { } duration && end.Ticks > duration))
        {
            return new SegmentEditResult(SegmentEditError.Invalid);
        }

        var targets = new List<Guid> { fileId };
        if (applyToSeason && file.Kind == MediaItemKind.Episode && file.ParentId is { } seasonId)
        {
            var items = await access.ItemsAsync(cancellationToken);
            targets.AddRange(await (
                    from other in db.MediaFiles.AsNoTracking()
                    join episode in items on other.MediaItemId equals episode.Id
                    where episode.ParentId == seasonId && episode.Kind == MediaItemKind.Episode && other.Id != fileId
                        && other.State == MediaFileState.Present && (other.DurationTicks == null || other.DurationTicks >= end.Ticks)
                        && !db.MediaSegments.Any(s => s.MediaFileId == other.Id && s.Type == type)
                    select other.Id)
                .ToListAsync(cancellationToken));
        }

        var existing = await db.MediaSegments.SingleOrDefaultAsync(s => s.MediaFileId == fileId && s.Type == type, cancellationToken);
        if (existing is null)
        {
            db.MediaSegments.Add(new MediaSegment(fileId, type, start, end));
        }
        else
        {
            existing.Change(start, end);
        }

        db.MediaSegments.AddRange(targets.Skip(1).Select(id => new MediaSegment(id, type, start, end)));
        await db.SaveChangesAsync(cancellationToken);
        return new SegmentEditResult(null, targets.Count);
    }

    public async Task<SegmentEditResult> ClearAsync(Guid fileId, MediaSegmentType type, CancellationToken cancellationToken)
    {
        if (await FindAsync(fileId, cancellationToken) is null)
        {
            return new SegmentEditResult(SegmentEditError.NotFound);
        }

        if (!(await access.GetContextAsync(cancellationToken)).CanEditMetadata)
        {
            return new SegmentEditResult(SegmentEditError.Forbidden);
        }

        var removed = await db.MediaSegments.Where(s => s.MediaFileId == fileId && s.Type == type).ExecuteDeleteAsync(cancellationToken);
        return new SegmentEditResult(null, removed);
    }

    private async Task<FileRow?> FindAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        return await (
                from file in db.MediaFiles.AsNoTracking()
                join item in items on file.MediaItemId equals item.Id
                where file.Id == fileId
                select new FileRow(file.DurationTicks, item.Kind, item.ParentId))
            .SingleOrDefaultAsync(cancellationToken);
    }

    private sealed record FileRow(long? DurationTicks, MediaItemKind Kind, Guid? ParentId);
}
