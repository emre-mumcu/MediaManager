using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
using MediaManager.Application.Metadata;
using MediaManager.Application.Scanning;
using MediaManager.Application.Scanning.Naming;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Common;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DomainArtwork = MediaManager.Domain.Artworks.Artwork;

namespace MediaManager.Application.Artworks;

/// <summary>
/// Kapak görselleri (P0 §6, Architecture §6.5, İB 6.6a). Her tür (poster, backdrop, thumb) için kaynak önceliği:
/// <list type="number">
/// <item>Kullanıcının seçtiği veya yüklediği görsel: hiç değiştirilmez (İB 6.6b).</item>
/// <item>Klasördeki yerel görsel (<see cref="LocalFileNames"/>): <c>Film-poster.jpg</c> gibi videoya özel adlar genel adlardan
/// (<c>poster.jpg</c>, <c>folder.jpg</c>, <c>fanart.jpg</c>) önce gelir. Thumb yoksa backdrop görseli kullanılır. Dosya değişince
/// (yol veya değişiklik zamanı) yeniden üretilir.</item>
/// <item>Videoya gömülü kapak (<c>attached_pic</c>): yalnızca poster.</item>
/// <item>Video karesi (<see cref="FrameSelectionPolicy"/>); HDR videoda tone mapping uygulanır.</item>
/// </list>
/// Dizi kapağı dizi klasöründen, sezon kapağı dizi klasöründeki <c>season01-poster.jpg</c> veya sezon klasöründen; yoksa ilk
/// bölümün karesinden üretilir. Yerel görseli silinen öğe kareye döner. Medya klasörlerine yazılmaz; dosyalar yalnızca okunur.
/// </summary>
public sealed class ArtworkService(
    IMediaDbContext db,
    IMediaFileSystem fileSystem,
    IVideoFrameSource frameSource,
    IArtworkRenderer renderer,
    IDbWriteGate writeGate,
    IOptionsMonitor<ArtworkOptions> options,
    TimeProvider timeProvider,
    ILogger<ArtworkService> logger)
{
    internal const int MaxParallelItems = 2;

    private static readonly ArtworkType[] Types = [ArtworkType.Poster, ArtworkType.Backdrop, ArtworkType.Thumb];

    /// <summary>Kütüphanedeki öğelerin görsellerini kaynak önceliğine göre üretir veya yeniler.</summary>
    /// <returns>Görseli değişen öğe sayısı.</returns>
    public async Task<int> RefreshAsync(Guid libraryId, IJobProgress progress, CancellationToken cancellationToken)
    {
        var items = await db.MediaItems
            .Include(item => item.Files).ThenInclude(file => file.Streams)
            .Where(item => item.LibraryId == libraryId && item.Kind != MediaItemKind.Photo) // fotoğraf görselleri: PhotoProcessingService
            .ToListAsync(cancellationToken);
        var folders = await db.LibraryFolders.AsNoTracking().Where(f => f.LibraryId == libraryId).ToDictionaryAsync(f => f.Id, cancellationToken);
        var itemIds = items.Select(i => i.Id).ToList();
        var artworks = await db.Artworks.Where(a => itemIds.Contains(a.MediaItemId)).ToListAsync(cancellationToken);
        var existing = artworks.ToDictionary(a => (a.MediaItemId, a.Type));

        var listings = new DirectoryListings(fileSystem);
        var plans = items
            .Select(item => Plan(item, items, folders, existing, listings))
            .OfType<ArtworkPlan>()
            .ToList();

        var results = new ItemResult?[plans.Count];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, plans.Count),
            new ParallelOptions { MaxDegreeOfParallelism = MaxParallelItems, CancellationToken = cancellationToken },
            async (index, token) => results[index] = await ExecuteAsync(plans[index], token));

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var changed = 0;
        foreach (var result in results.OfType<ItemResult>())
        {
            foreach (var output in result.Outputs)
            {
                var file = output.File;
                if (existing.TryGetValue((result.ItemId, file.Type), out var current))
                {
                    current.Replace(output.Source, file.CachePath, file.Width, file.Height, now, output.FrameTime, output.Origin);
                }
                else
                {
                    db.Artworks.Add(DomainArtwork.Create(result.ItemId, file.Type, output.Source, file.CachePath, file.Width, file.Height, now, output.FrameTime, output.Origin));
                }
            }

            changed += result.Outputs.Count > 0 ? 1 : 0;
        }

        await using (await writeGate.AcquireAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        progress.Report(1, JobMessage.Of(JobMessageKind.ArtworkCompleted, changed));
        logger.LogInformation("Kapak görselleri: {Changed}/{Planned} öğe güncellendi", changed, plans.Count);
        return changed;
    }

    /// <summary>Bir öğe için hangi türün hangi kaynaktan yeniden üretileceği; yapılacak iş yoksa <see langword="null"/>.</summary>
    private static ArtworkPlan? Plan(
        MediaItem item,
        List<MediaItem> items,
        Dictionary<Guid, LibraryFolder> folders,
        Dictionary<(Guid, ArtworkType), DomainArtwork> existing,
        DirectoryListings listings)
    {
        var file = SourceFile(item, items, folders);
        if (file is null)
        {
            return null;
        }

        var folder = folders[file.LibraryFolderId];
        var local = LocalImages(item, file, folder, listings);
        var cover = item.Kind is MediaItemKind.Movie or MediaItemKind.Video or MediaItemKind.Episode
            ? file.Streams.FirstOrDefault(s => s.Type == MediaStreamType.Video && s.IsAttachedPicture)?.StreamIndex
            : null;

        var localJobs = new Dictionary<string, (FileEntry Entry, List<ArtworkType> Types)>(StringComparer.OrdinalIgnoreCase);
        var embedded = new List<ArtworkType>();
        var frame = new List<ArtworkType>();
        foreach (var type in Types)
        {
            existing.TryGetValue((item.Id, type), out var current);
            if (current?.Source == ArtworkSource.User)
            {
                continue;
            }

            if (local.TryGetValue(type, out var image))
            {
                if (current is not { Source: ArtworkSource.LocalFile } || !string.Equals(current.SourceRelativePath, image.RelativePath, StringComparison.OrdinalIgnoreCase)
                    || current.SourceModifiedAt != image.ModifiedAtUtc)
                {
                    if (!localJobs.TryGetValue(image.RelativePath, out var job))
                    {
                        localJobs[image.RelativePath] = job = (image, []);
                    }

                    job.Types.Add(type);
                }
            }
            else if (type == ArtworkType.Poster && cover is not null)
            {
                if (current?.Source != ArtworkSource.Embedded)
                {
                    embedded.Add(type);
                }
            }
            else if (current is null || current.Source is ArtworkSource.LocalFile or ArtworkSource.Embedded)
            {
                // Görsel yok veya yerel/gömülü kaynağı artık yok: kareye dönülür.
                frame.Add(type);
            }
        }

        return localJobs.Count == 0 && embedded.Count == 0 && frame.Count == 0
            ? null
            : new ArtworkPlan(item.Id, folder, file, cover, localJobs.Values.ToList(), embedded, frame);
    }

    /// <summary>
    /// Görsel kaynağı olan video dosyası: film, video ve bölümde ana dosya; dizide ilk normal sezonun ilk bölümü, sezonda ilk bölümü
    /// (özel bölümler sonda). Dosya çevrimiçi klasörde ve mevcut olmalıdır.
    /// </summary>
    private static MediaFile? SourceFile(MediaItem item, List<MediaItem> items, Dictionary<Guid, LibraryFolder> folders)
    {
        bool Online(MediaFile file) => folders.TryGetValue(file.LibraryFolderId, out var folder) && folder.Status == SourceStatus.Online;

        if (item.Kind is MediaItemKind.Series or MediaItemKind.Season)
        {
            var seasons = items.Where(s => s.Kind == MediaItemKind.Season).ToDictionary(s => s.Id, s => s.IndexNumber ?? 0);
            return items
                .Where(e => e.Kind == MediaItemKind.Episode && (item.Kind == MediaItemKind.Series ? e.SeriesId == item.Id : e.ParentId == item.Id))
                .OrderBy(e => e.ParentId is { } season && seasons.TryGetValue(season, out var number) ? (number == Season.Specials ? int.MaxValue : number) : int.MaxValue)
                .ThenBy(e => e.IndexNumber ?? int.MaxValue).ThenBy(e => e.PremiereDate)
                .Select(e => MetadataFiles.Primary(e.Files.Where(Online)))
                .FirstOrDefault(f => f is not null);
        }

        return MetadataFiles.Primary(item.Files.Where(Online));
    }

    /// <summary>Öğenin yerel görselleri türe göre (docs/Media-Naming.md "Yerel görseller ve NFO").</summary>
    private static Dictionary<ArtworkType, FileEntry> LocalImages(MediaItem item, MediaFile file, LibraryFolder folder, DirectoryListings listings)
    {
        var result = new Dictionary<ArtworkType, FileEntry>();
        var segments = file.RelativePath.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        var directory = Path.GetDirectoryName(file.RelativePath) ?? string.Empty;
        var baseName = Path.GetFileNameWithoutExtension(file.RelativePath);

        switch (item.Kind)
        {
            case MediaItemKind.Series when segments.Length >= 2:
                Add(listings.Classified(folder, segments[0]), image => image.VideoBaseName is null && image.Season is null);
                break;
            case MediaItemKind.Season when segments.Length >= 2:
                Add(listings.Classified(folder, segments[0]), image => image.Season == item.IndexNumber);
                if (segments.Length >= 3)
                {
                    Add(listings.Classified(folder, Path.Join(segments[0], segments[1])), image => image.VideoBaseName is null && image.Season is null);
                }

                break;
            case MediaItemKind.Movie:
                var images = listings.Classified(folder, directory);
                Add(images, image => string.Equals(image.VideoBaseName, baseName, StringComparison.OrdinalIgnoreCase));
                if (directory.Length > 0)
                {
                    // Klasördeki genel adlar (poster.jpg) o klasörün filmine aittir; kütüphane kökünde kullanılmaz.
                    Add(images, image => image.VideoBaseName is null && image.Season is null);
                }

                break;
            case MediaItemKind.Episode or MediaItemKind.Video:
                Add(listings.Classified(folder, directory), image => string.Equals(image.VideoBaseName, baseName, StringComparison.OrdinalIgnoreCase));
                break;
        }

        // Thumb görseli yoksa backdrop görselinden üretilir.
        if (!result.ContainsKey(ArtworkType.Thumb) && result.TryGetValue(ArtworkType.Backdrop, out var backdrop) && item.Kind != MediaItemKind.Season)
        {
            result[ArtworkType.Thumb] = backdrop;
        }

        return result;

        void Add(IReadOnlyList<(FileEntry Entry, LocalArtwork Image)> candidates, Func<LocalArtwork, bool> accept)
        {
            foreach (var (entry, image) in candidates.Where(c => accept(c.Image)).OrderBy(c => c.Entry.RelativePath, StringComparer.OrdinalIgnoreCase))
            {
                result.TryAdd(image.Type, entry);
            }
        }
    }

    private async Task<ItemResult?> ExecuteAsync(ArtworkPlan plan, CancellationToken cancellationToken)
    {
        string videoPath;
        try
        {
            // Yollar veritabanından gelir; yine de klasör dışına çıkmadığı doğrulanır (S3).
            videoPath = LibraryFolder.ResolveFullPath(plan.Folder.Path, plan.File.RelativePath);
        }
        catch (DomainException exception)
        {
            logger.LogWarning("Kapak üretilemedi (geçersiz yol): {RelativePath}: {Reason}", plan.File.RelativePath, exception.Message);
            return null;
        }

        var outputs = new List<Output>();
        var frameTypes = new List<ArtworkType>(plan.FrameTypes);
        foreach (var (entry, types) in plan.LocalImages)
        {
            IReadOnlyList<RenderedArtwork>? rendered = null;
            try
            {
                rendered = await renderer.RenderFromFileAsync(LibraryFolder.ResolveFullPath(plan.Folder.Path, entry.RelativePath), plan.ItemId, types, cancellationToken);
            }
            catch (DomainException exception)
            {
                logger.LogWarning("Yerel görsel yolu geçersiz: {RelativePath}: {Reason}", entry.RelativePath, exception.Message);
            }

            if (rendered is null)
            {
                logger.LogWarning("Yerel görsel okunamadı, video karesi kullanılacak: {Folder} / {RelativePath}", plan.Folder.Path, entry.RelativePath);
                frameTypes.AddRange(types);
                continue;
            }

            var origin = new ArtworkOrigin(entry.RelativePath, entry.ModifiedAtUtc);
            outputs.AddRange(rendered.Select(file => new Output(file, ArtworkSource.LocalFile, null, origin)));
        }

        if (plan.EmbeddedTypes.Count > 0 && plan.CoverStream is { } coverStream)
        {
            using var cover = await frameSource.ExtractAttachedPictureAsync(videoPath, coverStream, cancellationToken);
            if (cover is null)
            {
                frameTypes.AddRange(plan.EmbeddedTypes);
            }
            else
            {
                var rendered = await renderer.RenderAsync(cover, plan.ItemId, plan.EmbeddedTypes, cancellationToken);
                outputs.AddRange(rendered.Select(file => new Output(file, ArtworkSource.Embedded, null, null)));
            }
        }

        if (frameTypes.Count > 0 && await CaptureFrameAsync(videoPath, plan.File, cancellationToken) is { } frame)
        {
            using (frame)
            {
                var rendered = await renderer.RenderAsync(frame, plan.ItemId, frameTypes, cancellationToken);
                outputs.AddRange(rendered.Select(file => new Output(file, ArtworkSource.VideoFrame, frame.Time, null)));
            }
        }

        return new ItemResult(plan.ItemId, outputs);
    }

    /// <summary>
    /// Aday zamanlardan ilk kullanılabilir kare (siyah ve tek renk kareler atlanır); hiçbiri kullanılabilir değilse ilk alınan kare
    /// (P0 §6). HDR videoda kare tone mapping ile alınır.
    /// </summary>
    private async Task<IVideoFrame?> CaptureFrameAsync(string videoPath, MediaFile file, CancellationToken cancellationToken)
    {
        var stream = file.Streams.Where(s => s.Type == MediaStreamType.Video && !s.IsAttachedPicture).OrderBy(s => s.StreamIndex).FirstOrDefault();
        if (stream is null || file.DurationTicks is not { } ticks)
        {
            return null;
        }


        IVideoFrame? fallback = null;
        foreach (var time in FrameSelectionPolicy.Candidates(TimeSpan.FromTicks(ticks), options.CurrentValue.FrameSeconds))
        {
            var frame = await frameSource.CaptureAsync(videoPath, stream.StreamIndex, time, stream.HdrFormat, cancellationToken);
            if (frame is null)
            {
                continue;
            }

            if (FrameSelectionPolicy.IsUsable(frame.Statistics))
            {
                fallback?.Dispose();
                return frame;
            }

            if (fallback is null)
            {
                fallback = frame;
            }
            else
            {
                frame.Dispose();
            }
        }

        if (fallback is null)
        {
            logger.LogWarning("Kapak için kare çıkarılamadı: {Video}", videoPath);
        }

        return fallback;
    }

    private sealed record ArtworkPlan(
        Guid ItemId,
        LibraryFolder Folder,
        MediaFile File,
        int? CoverStream,
        List<(FileEntry Entry, List<ArtworkType> Types)> LocalImages,
        List<ArtworkType> EmbeddedTypes,
        List<ArtworkType> FrameTypes);

    private sealed record Output(RenderedArtwork File, ArtworkSource Source, TimeSpan? FrameTime, ArtworkOrigin? Origin);

    private sealed record ItemResult(Guid ItemId, List<Output> Outputs);

    /// <summary>Klasör listeleri ve sınıflandırılmış yerel görseller; aynı klasör bir turda bir kez listelenir.</summary>
    private sealed class DirectoryListings(IMediaFileSystem fileSystem)
    {
        private readonly Dictionary<string, IReadOnlyList<(FileEntry, LocalArtwork)>> _cache = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<(FileEntry Entry, LocalArtwork Image)> Classified(LibraryFolder folder, string directory)
        {
            var key = $"{folder.Id:N}|{directory}";
            if (_cache.TryGetValue(key, out var cached))
            {
                return cached;
            }

            var files = fileSystem.ListFiles(folder.Path, directory);
            var videoNames = files.Where(f => VideoFileExtensions.IsVideo(f.RelativePath)).Select(f => Path.GetFileNameWithoutExtension(f.RelativePath)).ToList();
            var classified = files
                .Select(f => (Entry: f, Image: LocalFileNames.ClassifyImage(Path.GetFileName(f.RelativePath), videoNames)))
                .Where(x => x.Image is not null)
                .Select(x => (x.Entry, x.Image!))
                .ToList();
            _cache[key] = classified;
            return classified;
        }
    }
}
