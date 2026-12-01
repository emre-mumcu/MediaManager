using System.Collections.Concurrent;
using System.Globalization;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Security;
using MediaManager.Domain.Common;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Playback;

public enum SubtitleStatus
{
    Found,
    NotFound,

    /// <summary>Görüntü tabanlı altyazı (PGS, VobSub): yalnızca videoya gömülerek gösterilebilir (İB 7.5).</summary>
    ImageBased,

    /// <summary>Dosya okunamadı veya FFmpeg çeviremedi.</summary>
    Failed,
}

/// <summary>Önbellekteki WebVTT dosyası; <c>Version</c> kaynak dosyanın değişiklik zamanından gelir (ETag).</summary>
public sealed record SubtitleFile(string Path, string Version, DateTime LastModifiedUtc);

/// <summary>
/// Altyazıların WebVTT olarak sunulması (Architecture §6.7, İB 7.3): gömülü metin altyazısı veya harici altyazı dosyası ilk istekte
/// FFmpeg ile çevrilir ve <c>{Cache}\subtitles\{dosya}\</c> altında saklanır; kaynak değişince yeniden çevrilir. Yol yalnızca
/// veritabanından gelir; dosyanın öğesi kullanıcıya görünmüyorsa (ADR-0015) altyazı "yok" sayılır.
/// </summary>
public sealed class SubtitleService(IMediaDbContext db, MediaAccess access, SubtitleConversions conversions)
{
    /// <summary>Harici altyazı dosyası için üst sınır; altyazılar birkaç yüz KB'dir.</summary>
    public const long MaxExternalBytes = 10 * 1024 * 1024;

    public async Task<(SubtitleStatus Status, SubtitleFile? File)> GetEmbeddedAsync(Guid fileId, int streamIndex, CancellationToken cancellationToken)
    {
        if (await FindAsync(fileId, cancellationToken) is not { } row)
        {
            return (SubtitleStatus.NotFound, null);
        }

        var stream = await db.MediaFiles.AsNoTracking().Where(f => f.Id == fileId)
            .SelectMany(f => f.Streams)
            .Where(s => s.StreamIndex == streamIndex && s.Type == MediaStreamType.Subtitle)
            .Select(s => new { s.IsImageSubtitle })
            .SingleOrDefaultAsync(cancellationToken);
        if (stream is null)
        {
            return (SubtitleStatus.NotFound, null);
        }

        if (stream.IsImageSubtitle)
        {
            return (SubtitleStatus.ImageBased, null);
        }

        var track = "e" + streamIndex.ToString(CultureInfo.InvariantCulture);
        return await conversions.GetAsync(fileId, track, row.ModifiedAt, () => Resolve(row.Folder, row.RelativePath), streamIndex, cancellationToken);
    }

    public async Task<(SubtitleStatus Status, SubtitleFile? File)> GetExternalAsync(Guid fileId, Guid subtitleId, CancellationToken cancellationToken)
    {
        if (await FindAsync(fileId, cancellationToken) is not { } row)
        {
            return (SubtitleStatus.NotFound, null);
        }

        var subtitle = await db.ExternalSubtitles.AsNoTracking().SingleOrDefaultAsync(s => s.Id == subtitleId && s.MediaFileId == fileId, cancellationToken);
        if (subtitle is null)
        {
            return (SubtitleStatus.NotFound, null);
        }

        if (subtitle.SizeBytes > MaxExternalBytes)
        {
            return (SubtitleStatus.Failed, null);
        }

        return await conversions.GetAsync(fileId, $"x{subtitleId:N}", subtitle.ModifiedAt, () => Resolve(row.Folder, subtitle.RelativePath), null, cancellationToken);
    }

    private async Task<SourceRow?> FindAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var items = await access.ItemsAsync(cancellationToken);
        return await (
                from file in db.MediaFiles.AsNoTracking()
                join item in items on file.MediaItemId equals item.Id
                join folder in db.LibraryFolders.AsNoTracking() on file.LibraryFolderId equals folder.Id
                where file.Id == fileId && file.State == MediaFileState.Present && folder.Status == SourceStatus.Online
                select new SourceRow(folder, file.RelativePath, file.ModifiedAt))
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>Göreli yol klasör dışına çıkıyorsa (veritabanı bozulması) <see langword="null"/>.</summary>
    private static string? Resolve(LibraryFolder folder, string relativePath)
    {
        try
        {
            return folder.ResolveFullPath(relativePath);
        }
        catch (DomainException)
        {
            return null;
        }
    }

    private sealed record SourceRow(LibraryFolder Folder, string RelativePath, DateTime ModifiedAt);
}

/// <summary>
/// Altyazı çevirilerinin önbelleği ve eşzamanlılığı (singleton): aynı altyazı aynı anda bir kez çevrilir, en fazla
/// <see cref="MaxConcurrent"/> FFmpeg süreci çalışır. Çıktı geçici dosyaya yazılıp taşınır; eski sürümler silinir.
/// </summary>
public sealed class SubtitleConversions(ISubtitleConverter converter, AppPaths paths)
{
    public const int MaxConcurrent = 2;
    public const string DirectoryName = "subtitles";

    private readonly SemaphoreSlim _slots = new(MaxConcurrent);
    private readonly ConcurrentDictionary<string, Lazy<Task<bool>>> _running = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="fileId">Video dosyası (önbellek dizini).</param>
    /// <param name="track">Parça anahtarı: <c>e{indeks}</c> gömülü, <c>x{kimlik}</c> harici.</param>
    /// <param name="sourceModifiedUtc">Kaynağın değişiklik zamanı (sürüm).</param>
    /// <param name="sourcePath">Kaynağın tam yolu; yalnızca çeviri gerekirse çözülür.</param>
    /// <param name="streamIndex">Gömülü akış indeksi.</param>
    /// <param name="cancellationToken">İptal (yalnızca bekleyen isteği bırakır; çeviri tamamlanır).</param>
    public async Task<(SubtitleStatus Status, SubtitleFile? File)> GetAsync(
        Guid fileId, string track, DateTime sourceModifiedUtc, Func<string?> sourcePath, int? streamIndex, CancellationToken cancellationToken)
    {
        var version = sourceModifiedUtc.Ticks.ToString("x", CultureInfo.InvariantCulture);
        var directory = Path.Combine(paths.Cache, DirectoryName, fileId.ToString("N"));
        var output = Path.Combine(directory, $"{track}-{version}.vtt");
        if (!File.Exists(output))
        {
            var work = _running.GetOrAdd(output, _ => new Lazy<Task<bool>>(() => ConvertAsync(directory, track, output, sourcePath, streamIndex)));
            bool converted;
            try
            {
                converted = await work.Value.WaitAsync(cancellationToken);
            }
            finally
            {
                if (work.Value.IsCompleted)
                {
                    _running.TryRemove(new KeyValuePair<string, Lazy<Task<bool>>>(output, work));
                }
            }

            if (!converted)
            {
                return (SubtitleStatus.Failed, null);
            }
        }

        return (SubtitleStatus.Found, new SubtitleFile(output, version, File.GetLastWriteTimeUtc(output)));
    }

    private async Task<bool> ConvertAsync(string directory, string track, string output, Func<string?> sourcePath, int? streamIndex)
    {
        if (sourcePath() is not { } source)
        {
            return false;
        }

        await _slots.WaitAsync();
        try
        {
            Directory.CreateDirectory(directory);
            var temporary = output + ".tmp";
            if (!await converter.ConvertAsync(source, streamIndex, temporary, CancellationToken.None) || !File.Exists(temporary))
            {
                File.Delete(temporary);
                return false;
            }

            File.Move(temporary, output, overwrite: true);
            foreach (var old in Directory.EnumerateFiles(directory, $"{track}-*.vtt").Where(path => !string.Equals(path, output, StringComparison.OrdinalIgnoreCase)))
            {
                File.Delete(old);
            }

            return true;
        }
        finally
        {
            _slots.Release();
        }
    }
}
