using System.Collections.Frozen;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
using MediaManager.Application.Libraries;
using MediaManager.Application.Metadata;
using MediaManager.Application.Scanning.Naming;
using MediaManager.Domain.Common;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Application.Scanning;

/// <summary>Bir taramanın özeti.</summary>
/// <param name="FilesSeen">Çevrimiçi klasörlerde bulunan video dosyaları.</param>
/// <param name="Added">Yeni kaydedilen video dosyaları (yeni öğe, mevcut filmin yeni sürümü veya ekstra).</param>
/// <param name="Changed">Boyutu veya tarihi değişen, yeniden analiz edilecek dosyalar.</param>
/// <param name="Skipped">Kaydedilemeyen dosyalar (geçersiz yol); her biri için tarama sorunu yazılır.</param>
/// <param name="OfflineFolders">Taranamayan klasörler (çevrimdışı veya izin yok).</param>
/// <param name="Missing">Bu taramada kaybolan dosyalar.</param>
/// <param name="Restored">Kayıp durumundan geri gelen dosyalar.</param>
/// <param name="Moved">Parmak iziyle yeni konumuna bağlanan dosyalar.</param>
/// <param name="Issues">Yazılan tarama sorunları.</param>
public sealed record ScanSummary(
    int FilesSeen, int Added, int Changed, int Skipped, int OfflineFolders, int Missing, int Restored, int Moved, int Issues);

/// <summary>
/// Kütüphane klasörlerini tarar ve veritabanıyla karşılaştırır (Architecture §6.3):
/// <list type="number">
/// <item>Çevrimiçi klasörler listelenir; çevrimdışı klasörlerin kayıtlarına dokunulmaz.</item>
/// <item>Fark: yeni, değişmiş, geri gelen ve kaybolan dosyalar. Kaybolan dosya silinmez, <see cref="MediaFileState.Missing"/> olur.</item>
/// <item>Taşınma: yeni dosyanın parmak izi kayıp bir dosyanınkiyle aynıysa kayıt yeni konuma bağlanır (ADR-0018).</item>
/// <item>Yeni dosyalar: aynı ad ve yıldaki filmler tek öğede toplanır (sürüm/parça), ekstralar sahibine bağlanır, tanınmayanlar
/// eşleşmemiş içerik olur.</item>
/// <item>Harici altyazılar videolara bağlanır.</item>
/// <item>Sorunlar (<see cref="ScanIssue"/>) taranan klasörler için yeniden yazılır.</item>
/// </list>
/// Uygulama medya klasörlerine yazmaz; dosyalar yalnızca okunur.
/// </summary>
public sealed class LibraryScanner(
    IMediaDbContext db,
    IMediaFileSystem fileSystem,
    IDbWriteGate writeGate,
    TimeProvider timeProvider,
    LocalMetadataService metadata,
    ILogger<LibraryScanner> logger)
{
    /// <summary>Bir transaction'da kaydedilen en fazla yeni/değişen kayıt (ADR-0017).</summary>
    internal const int BatchSize = 500;

    private IMediaDbContext Db => db;

    private IMediaFileSystem FileSystem => fileSystem;

    private ILogger Logger => logger;

    private LocalMetadataService Metadata => metadata;

    private TimeZoneInfo LocalTimeZone => timeProvider.LocalTimeZone;

    /// <summary>Videonun yanındaki altyazı klasörleri (docs/Media-Naming.md): içindeki altyazılar üst klasördeki videolara aittir.</summary>
    private static readonly FrozenSet<string> SubtitleFolders =
        new[] { "Subs", "Subtitles", "Altyazı", "Altyazılar" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Kütüphaneyi tarar.</summary>
    /// <param name="libraryId">Taranacak kütüphane.</param>
    /// <param name="jobId">Taramayı çalıştıran iş; sorunlar bu işe bağlanır. Doğrudan çağrılarda <see langword="null"/>.</param>
    /// <param name="progress">İlerleme bildirimi.</param>
    /// <param name="cancellationToken">İptal.</param>
    public async Task<ScanSummary> ScanAsync(Guid libraryId, Guid? jobId, IJobProgress progress, CancellationToken cancellationToken)
    {
        var library = await db.MediaLibraries.Include(l => l.Folders).SingleOrDefaultAsync(l => l.Id == libraryId, cancellationToken)
            ?? throw new InvalidOperationException("Kütüphane bulunamadı.");

        if (!LibraryService.SupportedKinds.Contains(library.Kind))
        {
            throw new InvalidOperationException($"{library.Kind} türündeki kütüphanelerin taranması henüz desteklenmiyor.");
        }

        var run = new ScanRun(this, library, jobId, progress, timeProvider.GetUtcNow().UtcDateTime);
        var summary = await run.ExecuteAsync(cancellationToken);
        logger.LogInformation("Kütüphane tarandı: {Library} {@Summary}", library.Name, summary);
        return summary;
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        await using (await writeGate.AcquireAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static string Key(Guid folderId, string relativePath) => $"{folderId:N}|{relativePath}";

    private static string DirectoryOf(string relativePath) => Path.GetDirectoryName(relativePath) ?? string.Empty;

    private static bool SameLabel(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Film ve dizi kimliği: ayrıştırılan ad ve yıl (büyük/küçük harf duyarsız).</summary>
    private static string TitleKey(string title, int? year) => $"{year}|{title}";

    /// <summary>Kütüphanedeki diziler, sezonlar ve bölümler; yeni bölüm dosyalarını mevcut kayıtlara bağlamak için.</summary>
    private sealed class SeriesIndex
    {
        /// <summary>
        /// Dizi anahtarı hem dizinin kayıtlı adından hem de bölümlerinin dosya yollarından üretilir; NFO veya kullanıcı diziyi yeniden
        /// adlandırsa da yeni bölümler aynı diziye bağlanır.
        /// </summary>
        public SeriesIndex(IEnumerable<MediaItem> items)
        {
            var all = items.ToList();
            var bySeriesId = all.OfType<Series>().ToDictionary(series => series.Id);
            foreach (var series in all.OfType<Series>().OrderBy(item => item.DateAdded))
            {
                Series.TryAdd(TitleKey(series.Title, series.Year), series);
            }

            foreach (var episode in all.OfType<Episode>().Where(item => item.SeriesId is not null))
            {
                foreach (var file in episode.Files)
                {
                    if (MediaPathParser.Parse(file.RelativePath, LibraryKind.TvShows) is { Kind: MediaPathKind.Episode } parsed
                        && bySeriesId.TryGetValue(episode.SeriesId!.Value, out var owner))
                    {
                        Series.TryAdd(TitleKey(parsed.Title, parsed.Year), owner);
                    }
                }
            }

            foreach (var season in all.OfType<Season>().Where(item => item.SeriesId is not null && item.IndexNumber is not null))
            {
                Seasons.TryAdd((season.SeriesId!.Value, season.IndexNumber!.Value), season);
            }

            foreach (var episode in all.OfType<Episode>().Where(item => item.ParentId is not null))
            {
                Episodes.TryAdd(EpisodeKey(episode.ParentId!.Value, episode.IndexNumber, episode.PremiereDate), episode);
            }
        }

        public Dictionary<string, Series> Series { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<(Guid SeriesId, int Number), Season> Seasons { get; } = [];

        public Dictionary<string, Episode> Episodes { get; } = new(StringComparer.Ordinal);

        /// <summary>Sezon içinde bölüm anahtarı: numara, numara yoksa yayın tarihi.</summary>
        public static string EpisodeKey(Guid seasonId, int? number, DateOnly? airDate) =>
            number is { } value
                ? $"{seasonId:N}|E{value.ToString(System.Globalization.CultureInfo.InvariantCulture)}"
                : $"{seasonId:N}|D{airDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}";
    }

    /// <summary>Taramada bulunan, veritabanında karşılığı olmayan video dosyası.</summary>
    private sealed record NewFile(LibraryFolder Folder, FileEntry Entry, ParsedMediaPath Parsed)
    {
        public string? Fingerprint { get; set; }
    }

    /// <summary>Tek bir taramanın durumu.</summary>
    private sealed class ScanRun(LibraryScanner scanner, MediaLibrary library, Guid? jobId, IJobProgress progress, DateTime now)
    {
        private readonly IMediaDbContext _db = scanner.Db;
        private readonly IMediaFileSystem _fileSystem = scanner.FileSystem;
        private readonly List<ScanIssue> _issues = [];
        private readonly List<LibraryFolder> _scanned = [];
        private readonly HashSet<Guid> _reportedFolders = [];
        private readonly HashSet<MediaFile> _seen = [];
        private readonly HashSet<MediaFile> _markedMissing = [];
        private readonly HashSet<Guid> _refresh = [];
        private readonly Dictionary<string, DateTime> _nfos = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<NewFile> _new = [];
        private readonly List<(LibraryFolder Folder, FileEntry Entry)> _subtitles = [];
        private List<MediaFile> _files = [];
        private List<MediaItem> _items = [];
        private int _filesSeen, _added, _changed, _skipped, _offline, _missing, _restored, _moved, _pending;

        public async Task<ScanSummary> ExecuteAsync(CancellationToken cancellationToken)
        {
            CheckFolders();

            var folderIds = library.Folders.Select(folder => folder.Id).ToList();
            _items = await _db.MediaItems.Where(item => item.LibraryId == library.Id).ToListAsync(cancellationToken);
            _files = await _db.MediaFiles.Where(file => folderIds.Contains(file.LibraryFolderId)).ToListAsync(cancellationToken);

            await DiffAsync(cancellationToken);
            await RelocateAsync(cancellationToken);
            await AddNewFilesAsync(cancellationToken);
            await SyncSubtitlesAsync(cancellationToken);
            await ReplaceIssuesAsync(cancellationToken);

            foreach (var folder in _scanned)
            {
                folder.MarkScanned(now);
            }

            library.MarkScanned(now);
            await scanner.SaveAsync(cancellationToken);

            // Yerel metadata (İB 6.5a, ADR-0033): yeni, değişen, taşınan ve NFO'su değişen öğeler.
            CollectNfoChanges();
            await scanner.Metadata.RefreshAsync(_refresh, cancellationToken);

            return new ScanSummary(_filesSeen, _added, _changed, _skipped, _offline, _missing, _restored, _moved, _issues.Count);
        }

        /// <summary>
        /// NFO'su eklenen, değişen veya silinen öğeler (taranan klasörlerde): öğenin NFO yeri (<see cref="NfoLocator"/>) ana dosyasından,
        /// dizi ve sezonda bir bölümünün dosyasından bulunur; dosyanın değişiklik zamanı öğede saklanan zamanla karşılaştırılır.
        /// </summary>
        private void CollectNfoChanges()
        {
            var scannedIds = _scanned.Select(folder => folder.Id).ToHashSet();
            var episodeFiles = _items
                .Where(item => item.Kind == MediaItemKind.Episode)
                .Select(item => (item.SeriesId, item.ParentId, File: MetadataFiles.Primary(item.Files)))
                .Where(entry => entry.File is not null)
                .OrderBy(entry => entry.File!.RelativePath, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var item in _items.Where(item => item.Kind != MediaItemKind.Photo))
            {
                var file = item.Kind switch
                {
                    MediaItemKind.Series => episodeFiles.FirstOrDefault(entry => entry.SeriesId == item.Id).File,
                    MediaItemKind.Season => episodeFiles.FirstOrDefault(entry => entry.ParentId == item.Id).File,
                    _ => MetadataFiles.Primary(item.Files),
                };
                if (file is null || !scannedIds.Contains(file.LibraryFolderId))
                {
                    continue;
                }

                DateTime? current = null;
                foreach (var candidate in NfoLocator.Candidates(item.Kind, file.RelativePath))
                {
                    if (_nfos.TryGetValue(Key(file.LibraryFolderId, candidate), out var modified))
                    {
                        current = modified;
                        break;
                    }
                }

                if (current != item.NfoModifiedAt || item.MetadataRefreshedAt is null)
                {
                    _refresh.Add(item.Id);
                }
            }
        }

        /// <summary>Klasörlerin erişilebilirliği. Çevrimdışı kaynak içeriğin silindiği anlamına gelmez (P0 §6).</summary>
        private void CheckFolders()
        {
            foreach (var folder in library.Folders)
            {
                switch (_fileSystem.ProbeFolder(folder.Path))
                {
                    case SourceStatus.Online:
                        folder.UpdateStatus(SourceStatus.Online, now);
                        _scanned.Add(folder);
                        _reportedFolders.Add(folder.Id);
                        break;
                    case SourceStatus.AccessDenied:
                        folder.UpdateStatus(SourceStatus.AccessDenied, now, "Klasör okunamıyor.");
                        _reportedFolders.Add(folder.Id);
                        Issue(folder, null, ScanIssueSeverity.Error, ScanIssueCode.AccessDenied);
                        _offline++;
                        break;
                    default:
                        folder.UpdateStatus(SourceStatus.Offline, now, "Klasöre erişilemiyor.");
                        _offline++;
                        scanner.Logger.LogWarning("Klasör çevrimdışı, atlandı: {Folder}", folder.Path);
                        break;
                }
            }
        }

        /// <summary>Dosya listesi ile kayıtların farkı: değişen, geri gelen, kaybolan ve yeni dosyalar.</summary>
        private async Task DiffAsync(CancellationToken cancellationToken)
        {
            var byPath = _files.ToDictionary(file => Key(file.LibraryFolderId, file.RelativePath), StringComparer.OrdinalIgnoreCase);
            var needsFingerprint = new List<(LibraryFolder Folder, MediaFile File)>();

            foreach (var folder in _scanned)
            {
                foreach (var entry in _fileSystem.EnumerateFiles(folder.Path, cancellationToken))
                {
                    if (entry.RelativePath.EndsWith(NfoLocator.Extension, StringComparison.OrdinalIgnoreCase))
                    {
                        _nfos[Key(folder.Id, entry.RelativePath)] = entry.ModifiedAtUtc;
                        continue;
                    }

                    if (SubtitleNameParser.IsSubtitle(entry.RelativePath))
                    {
                        if (!MediaPathParser.IsIgnored(entry.RelativePath))
                        {
                            _subtitles.Add((folder, entry));
                        }

                        continue;
                    }

                    var parsed = MediaPathParser.Parse(entry.RelativePath, library.Kind);
                    if (parsed.Kind == MediaPathKind.Ignored)
                    {
                        continue;
                    }

                    _filesSeen++;
                    if (!byPath.TryGetValue(Key(folder.Id, entry.RelativePath), out var file))
                    {
                        _new.Add(new NewFile(folder, entry, parsed));
                        continue;
                    }

                    _seen.Add(file);
                    if (file.State != MediaFileState.Present)
                    {
                        file.MarkPresent();
                        _restored++;
                        _pending++;
                    }

                    if (file.UpdateFileInfo(entry.SizeBytes, entry.ModifiedAtUtc))
                    {
                        _changed++;
                        _pending++;
                        _refresh.Add(file.MediaItemId);
                        needsFingerprint.Add((folder, file));
                    }
                    else if (file.Fingerprint is null)
                    {
                        // Parmak izi 6.3 öncesinde eklenen dosyalarda yoktur; bir kez hesaplanır.
                        needsFingerprint.Add((folder, file));
                    }

                    if (parsed.Movie is { } movie && (!SameLabel(file.VersionLabel, movie.VersionLabel) || file.PartNumber != movie.PartNumber))
                    {
                        file.SetVersion(VersionLabel(movie), movie.PartNumber);
                    }

                    await SaveIfNeededAsync(cancellationToken);
                }
            }

            var scannedIds = _scanned.Select(folder => folder.Id).ToHashSet();
            foreach (var file in _files.Where(file => scannedIds.Contains(file.LibraryFolderId) && !_seen.Contains(file) && file.State != MediaFileState.Missing))
            {
                file.MarkMissing(now);
                _markedMissing.Add(file);
                _missing++;
                _pending++;
            }

            foreach (var (folder, file) in needsFingerprint)
            {
                if (Fingerprint(folder, file.RelativePath) is { } fingerprint)
                {
                    file.SetFingerprint(fingerprint);
                    _pending++;
                    await SaveIfNeededAsync(cancellationToken);
                }
            }
        }

        /// <summary>
        /// Yeni dosyalar ile kayıp dosyaları parmak iziyle eşleştirir (ADR-0018): eşleşen kayıt yeni konuma bağlanır, öğe ve kullanıcı
        /// verisi korunur. Çevrimdışı klasördeki "mevcut" dosyalar aday değildir; yalnızca kayıp durumundakiler.
        /// </summary>
        private async Task RelocateAsync(CancellationToken cancellationToken)
        {
            var candidates = _files
                .Where(file => file.State == MediaFileState.Missing && file.Fingerprint is not null)
                .OrderBy(file => file.Id)
                .GroupBy(file => file.Fingerprint!, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => new Queue<MediaFile>(group), StringComparer.Ordinal);

            foreach (var newFile in _new.OrderBy(file => file.Entry.RelativePath, StringComparer.OrdinalIgnoreCase).ToList())
            {
                if (!IsValidPath(newFile.Folder, newFile.Entry.RelativePath))
                {
                    _new.Remove(newFile);
                    continue;
                }

                newFile.Fingerprint = Fingerprint(newFile.Folder, newFile.Entry.RelativePath);
                if (newFile.Fingerprint is null || !candidates.TryGetValue(newFile.Fingerprint, out var queue) || queue.Count == 0)
                {
                    continue;
                }

                var file = queue.Dequeue();
                file.Relocate(newFile.Folder.Id, newFile.Entry.RelativePath, newFile.Entry.SizeBytes, newFile.Entry.ModifiedAtUtc);
                _refresh.Add(file.MediaItemId);
                _new.Remove(newFile);
                _seen.Add(file);
                _moved++;
                if (_markedMissing.Remove(file))
                {
                    // Bu taramada kaybolup başka yerde bulunan dosya kayıp değil, taşınmıştır.
                    _missing--;
                }

                _pending++;
                await SaveIfNeededAsync(cancellationToken);
            }
        }

        /// <summary>Taşınma olmayan yeni dosyalar için kayıtlar. Ekstralar, sahipleri bulunabilsin diye filmlerden sonra işlenir.</summary>
        private async Task AddNewFilesAsync(CancellationToken cancellationToken)
        {
            var movies = new Dictionary<string, Movie>(StringComparer.OrdinalIgnoreCase);
            foreach (var movie in _items.OfType<Movie>().Where(item => item.ParentId is null).OrderBy(item => item.DateAdded))
            {
                movies.TryAdd(TitleKey(movie.Title, movie.Year), movie);

                // NFO veya kullanıcı filmi yeniden adlandırmış olabilir; yeni sürümler dosya adından gelen anahtarla da bulunur.
                foreach (var file in movie.Files)
                {
                    if (MediaPathParser.Parse(file.RelativePath, LibraryKind.Movies) is { Kind: MediaPathKind.Movie } parsed)
                    {
                        movies.TryAdd(TitleKey(parsed.Title, parsed.Year), movie);
                    }
                }
            }

            var series = new SeriesIndex(_items);
            var ordered = _new.OrderBy(file => file.Entry.RelativePath, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var newFile in ordered.Where(file => file.Parsed.Kind != MediaPathKind.Extra))
            {
                if (newFile.Parsed is { Kind: MediaPathKind.Movie, Movie: { } name })
                {
                    AddMovieFile(newFile, name, movies);
                }
                else if (newFile.Parsed is { Kind: MediaPathKind.Episode, Episode: { } episode })
                {
                    AddEpisodeFile(newFile, episode, series);
                }
                else if (library.Kind == LibraryKind.Photos)
                {
                    // Galeri öğesi (İB 8.1): zaman çizelgesi için dosya tarihi; fotoğrafta EXIF okununca düzeltilir.
                    var taken = TimeZoneInfo.ConvertTimeFromUtc(newFile.Entry.ModifiedAtUtc, scanner.LocalTimeZone);
                    Func<MediaItem> create = newFile.Parsed.Kind == MediaPathKind.Photo
                        ? () => new Photo(library.Id, newFile.Parsed.Title, now)
                        : () => new Video(library.Id, newFile.Parsed.Title, now);
                    if (TryCreate(newFile, create) is { } item)
                    {
                        item.SetDateTaken(taken);
                        AttachFile(item, newFile);
                    }
                }
                else
                {
                    AddItem(newFile, newFile.Parsed.Title, item => item.SetUnmatched(newFile.Parsed.Kind != MediaPathKind.Video, now));
                }

                await SaveIfNeededAsync(cancellationToken);
            }

            foreach (var newFile in ordered.Where(file => file.Parsed.Kind == MediaPathKind.Extra))
            {
                var extra = newFile.Parsed.Extra!;
                var title = extra.Title.Length > 0 ? extra.Title : Path.GetFileNameWithoutExtension(newFile.Entry.RelativePath);
                if (FindOwner(newFile, extra) is { } owner)
                {
                    AddItem(newFile, title, item => item.MarkAsExtra(owner.Id, extra.Type, now));
                }
                else
                {
                    Issue(newFile.Folder, newFile.Entry.RelativePath, ScanIssueSeverity.Warning, ScanIssueCode.ExtraWithoutOwner, extra.OwnerFolder);
                    AddItem(newFile, title, item => item.SetUnmatched(true, now));
                }

                await SaveIfNeededAsync(cancellationToken);
            }
        }

        /// <summary>
        /// Film dosyası: aynı ad ve yıldaki film varsa ona sürüm/parça olarak eklenir. Sürüm etiketi ve parça numarası aynı olan ikinci
        /// dosya yine eklenir ama "kopya" sorunu olarak raporlanır.
        /// </summary>
        private void AddMovieFile(NewFile newFile, ParsedName name, Dictionary<string, Movie> movies)
        {
            var key = TitleKey(newFile.Parsed.Title, newFile.Parsed.Year);
            if (!movies.TryGetValue(key, out var movie))
            {
                if (TryCreate(newFile, () => new Movie(library.Id, newFile.Parsed.Title, newFile.Parsed.Year, now)) is not Movie created)
                {
                    return;
                }

                movie = created;
                movies[key] = movie;
            }

            var label = VersionLabel(name);
            var duplicate = movie.Files.FirstOrDefault(other => other.State == MediaFileState.Present
                && SameLabel(other.VersionLabel, label) && other.PartNumber == name.PartNumber);
            var file = AttachFile(movie, newFile);
            file.SetVersion(label, name.PartNumber);
            if (duplicate is not null)
            {
                Issue(newFile.Folder, newFile.Entry.RelativePath, ScanIssueSeverity.Info, ScanIssueCode.Duplicate, duplicate.RelativePath);
            }
        }

        /// <summary>
        /// Bölüm dosyası (İB 6.4a): dizi ad ve yıla, sezon numaraya, bölüm numaraya (yoksa yayın tarihine) göre bulunur veya
        /// oluşturulur. Yayın tarihli bölümler yayın yılı numaralı sezona gider (kullanıcı kararı). Aynı bölümün ikinci dosyası
        /// yine eklenir ama "kopya" sorunu olarak raporlanır.
        /// </summary>
        private void AddEpisodeFile(NewFile newFile, ParsedEpisode parsed, SeriesIndex index)
        {
            var seriesKey = TitleKey(newFile.Parsed.Title, newFile.Parsed.Year);
            if (!index.Series.TryGetValue(seriesKey, out var series))
            {
                if (TryCreate(newFile, () => new Series(library.Id, newFile.Parsed.Title, newFile.Parsed.Year, now)) is not Series created)
                {
                    return;
                }

                series = index.Series[seriesKey] = created;
            }

            var seasonNumber = parsed.Season ?? parsed.AirDate?.Year ?? 1;
            if (!index.Seasons.TryGetValue((series.Id, seasonNumber), out var season))
            {
                if (TryCreate(newFile, () => new Season(library.Id, series.Id, seasonNumber, now)) is not Season created)
                {
                    return;
                }

                season = index.Seasons[(series.Id, seasonNumber)] = created;
            }

            var episodeKey = SeriesIndex.EpisodeKey(season.Id, parsed.Episode, parsed.AirDate);
            if (!index.Episodes.TryGetValue(episodeKey, out var episode))
            {
                if (TryCreate(newFile, () => new Episode(library.Id, series.Id, season.Id, parsed.Episode, parsed.EpisodeEnd, parsed.AirDate, parsed.EpisodeTitle, now))
                    is not Episode created)
                {
                    return;
                }

                episode = index.Episodes[episodeKey] = created;
            }

            var duplicate = episode.Files.FirstOrDefault(other => other.State == MediaFileState.Present);
            AttachFile(episode, newFile);
            if (duplicate is not null)
            {
                Issue(newFile.Folder, newFile.Entry.RelativePath, ScanIssueSeverity.Info, ScanIssueCode.Duplicate, duplicate.RelativePath);
            }
        }

        /// <summary>Tek dosyalı yeni öğe (kişisel video, eşleşmemiş içerik veya ekstra).</summary>
        private void AddItem(NewFile newFile, string title, Action<MediaItem> configure)
        {
            if (TryCreate(newFile, () => new Video(library.Id, title, now)) is { } item)
            {
                configure(item);
                AttachFile(item, newFile);
            }
        }

        private MediaItem? TryCreate(NewFile newFile, Func<MediaItem> create)
        {
            try
            {
                var item = create();
                _db.MediaItems.Add(item);
                _refresh.Add(item.Id);
                _items.Add(item);
                return item;
            }
            catch (DomainException exception)
            {
                Skip(newFile.Folder, newFile.Entry.RelativePath, exception.Message);
                return null;
            }
        }

        private MediaFile AttachFile(MediaItem item, NewFile newFile)
        {
            var file = item.AddFile(newFile.Folder.Id, newFile.Entry.RelativePath, newFile.Entry.SizeBytes, newFile.Entry.ModifiedAtUtc);
            if (newFile.Fingerprint is { } fingerprint)
            {
                file.SetFingerprint(fingerprint);
            }

            _files.Add(file);
            _refresh.Add(item.Id);
            _seen.Add(file);
            _added++;
            _pending++;
            return file;
        }

        /// <summary>
        /// Ekstranın sahibi: ekstranın ait olduğu klasörde dosyası bulunan film. Klasörde birden çok film varsa ekstra dosyasının adı
        /// hangi filmin adıyla başlıyorsa o (en uzun eşleşme) seçilir; belirlenemezse sahip yoktur.
        /// </summary>
        private MediaItem? FindOwner(NewFile newFile, ParsedExtra extra)
        {
            if (library.Kind == LibraryKind.TvShows)
            {
                return FindSeriesOwner(newFile, extra);
            }

            var candidates = _items
                .Where(item => item is Movie && item.ParentId is null)
                .Where(item => item.Files.Any(file => file.State == MediaFileState.Present && file.LibraryFolderId == newFile.Folder.Id
                    && string.Equals(DirectoryOf(file.RelativePath), extra.OwnerFolder, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (candidates.Count <= 1)
            {
                return candidates.SingleOrDefault();
            }

            var fileName = Path.GetFileNameWithoutExtension(newFile.Entry.RelativePath);
            var matches = candidates
                .Where(item => fileName.StartsWith(item.Title, StringComparison.OrdinalIgnoreCase))
                .GroupBy(item => item.Title.Length)
                .OrderByDescending(group => group.Key)
                .FirstOrDefault()
                ?.ToList();
            return matches is [var only] ? only : null;
        }

        /// <summary>
        /// Dizi ekstrasının sahibi: bölüm dosyaları ekstranın klasöründe veya altında olan tek dizi (<c>Dizi\Trailers</c>,
        /// <c>Dizi\Season 01\Extras</c>). Birden çok dizi varsa (ör. kütüphane kökü) sahip belirlenemez.
        /// </summary>
        private Series? FindSeriesOwner(NewFile newFile, ParsedExtra extra)
        {
            var prefix = extra.OwnerFolder.Length == 0 ? string.Empty : extra.OwnerFolder + Path.DirectorySeparatorChar;
            var owners = _items
                .Where(item => item.Kind == MediaItemKind.Episode && item.Files.Any(file => file.State == MediaFileState.Present
                    && file.LibraryFolderId == newFile.Folder.Id
                    && (string.Equals(DirectoryOf(file.RelativePath), extra.OwnerFolder, StringComparison.OrdinalIgnoreCase)
                        || file.RelativePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))))
                .Select(item => item.SeriesId)
                .Distinct()
                .ToList();
            return owners is [{ } seriesId] ? _items.OfType<Series>().SingleOrDefault(series => series.Id == seriesId) : null;
        }

        /// <summary>
        /// Harici altyazıları videolara bağlar (docs/Media-Naming.md). Altyazı videonun klasöründe veya onun <c>Subs</c> alt klasöründe
        /// aranır; eşleştirme sırası: tam ad, video adı (dil ve bayraklar çıkarılmış), klasördeki tek video.
        /// </summary>
        private async Task SyncSubtitlesAsync(CancellationToken cancellationToken)
        {
            var folderIds = library.Folders.Select(folder => folder.Id).ToList();
            var existing = await (
                    from subtitle in _db.ExternalSubtitles
                    join file in _db.MediaFiles on subtitle.MediaFileId equals file.Id
                    where folderIds.Contains(file.LibraryFolderId)
                    select subtitle)
                .ToListAsync(cancellationToken);
            var existingByKey = existing.ToDictionary(subtitle => Key(subtitle.MediaFileId, subtitle.RelativePath), StringComparer.OrdinalIgnoreCase);
            var videosByDirectory = _files
                .Where(file => file.State == MediaFileState.Present)
                .ToLookup(file => Key(file.LibraryFolderId, DirectoryOf(file.RelativePath)), StringComparer.OrdinalIgnoreCase);
            var kept = new HashSet<ExternalSubtitle>();

            foreach (var (folder, entry) in _subtitles)
            {
                var parsed = SubtitleNameParser.Parse(entry.RelativePath)!;
                var directory = DirectoryOf(entry.RelativePath);
                var videoDirectory = SubtitleFolders.Contains(Path.GetFileName(directory)) ? DirectoryOf(directory) : directory;
                var videos = videosByDirectory[Key(folder.Id, videoDirectory)].OrderBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase).ToList();

                // Önce tam ad: "This.Is.mkv" + "This.Is.srt" — ".Is" dil kodu (İzlandaca) sanılmasın; dil ve bayrak bilgisi yok.
                var video = videos.FirstOrDefault(file => BaseName(file).Equals(Path.GetFileNameWithoutExtension(entry.RelativePath), StringComparison.OrdinalIgnoreCase));
                if (video is not null)
                {
                    parsed = parsed with { Language = null, IsForced = false, IsDefault = false, IsHearingImpaired = false };
                }

                video ??= videos.FirstOrDefault(file => BaseName(file).Equals(parsed.VideoBaseName, StringComparison.OrdinalIgnoreCase));
                video ??= videos.Count == 1 ? videos[0] : null;
                if (video is null)
                {
                    Issue(folder, entry.RelativePath, ScanIssueSeverity.Info, ScanIssueCode.OrphanSubtitle);
                    continue;
                }

                if (existingByKey.TryGetValue(Key(video.Id, entry.RelativePath), out var subtitle))
                {
                    subtitle.UpdateFileInfo(entry.SizeBytes, entry.ModifiedAtUtc);
                    kept.Add(subtitle);
                    continue;
                }

                try
                {
                    subtitle = new ExternalSubtitle(video.Id, entry.RelativePath, parsed.Format, parsed.Language, parsed.IsForced, parsed.IsDefault,
                        parsed.IsHearingImpaired, entry.SizeBytes, entry.ModifiedAtUtc);
                }
                catch (DomainException exception)
                {
                    Issue(folder, entry.RelativePath, ScanIssueSeverity.Warning, ScanIssueCode.InvalidPath, exception.Message);
                    continue;
                }

                _db.ExternalSubtitles.Add(subtitle);
                existingByKey[Key(video.Id, entry.RelativePath)] = subtitle;
                kept.Add(subtitle);
                _pending++;
                await SaveIfNeededAsync(cancellationToken);
            }

            // Taranan klasörlerde artık bulunmayan veya sahibini yitiren altyazılar kaldırılır; çevrimdışı klasörlerinkine dokunulmaz.
            var scannedIds = _scanned.Select(folder => folder.Id).ToHashSet();
            var fileFolders = _files.ToDictionary(file => file.Id, file => file.LibraryFolderId);
            foreach (var subtitle in existing.Where(subtitle => !kept.Contains(subtitle)
                && fileFolders.TryGetValue(subtitle.MediaFileId, out var folderId) && scannedIds.Contains(folderId)))
            {
                _db.ExternalSubtitles.Remove(subtitle);
            }
        }

        /// <summary>Taranan (veya okunamayan) klasörlerin önceki sorunları bu taramanınkilerle değiştirilir.</summary>
        private async Task ReplaceIssuesAsync(CancellationToken cancellationToken)
        {
            var folderIds = _reportedFolders.ToList();
            var previous = await _db.ScanIssues.Where(issue => folderIds.Contains(issue.LibraryFolderId)).ToListAsync(cancellationToken);
            _db.ScanIssues.RemoveRange(previous);
            _db.ScanIssues.AddRange(_issues);
        }

        private bool IsValidPath(LibraryFolder folder, string relativePath)
        {
            try
            {
                MediaFile.ValidateRelativePath(relativePath);
                return true;
            }
            catch (DomainException exception)
            {
                Skip(folder, relativePath, exception.Message);
                return false;
            }
        }

        private void Skip(LibraryFolder folder, string relativePath, string reason)
        {
            _skipped++;
            Issue(folder, relativePath, ScanIssueSeverity.Warning, ScanIssueCode.InvalidPath, reason);
            scanner.Logger.LogWarning("Dosya atlandı: {Folder} / {RelativePath}: {Reason}", folder.Path, relativePath, reason);
        }

        private string? Fingerprint(LibraryFolder folder, string relativePath)
        {
            var fingerprint = _fileSystem.ComputeFingerprint(folder.Path, relativePath);
            if (fingerprint is null)
            {
                Issue(folder, relativePath, ScanIssueSeverity.Warning, ScanIssueCode.Unreadable);
            }

            return fingerprint;
        }

        private void Issue(LibraryFolder folder, string? relativePath, ScanIssueSeverity severity, ScanIssueCode code, string? detail = null) =>
            _issues.Add(new ScanIssue(jobId, folder.Id, relativePath, severity, code, detail, now));

        private async Task SaveIfNeededAsync(CancellationToken cancellationToken)
        {
            if (_pending < BatchSize)
            {
                return;
            }

            await scanner.SaveAsync(cancellationToken);
            _pending = 0;
            progress.Report(0, JobMessage.Of(JobMessageKind.ScanProgress, _filesSeen, _added));
        }

        private static string BaseName(MediaFile file) => Path.GetFileNameWithoutExtension(file.RelativePath);

        private static string? VersionLabel(ParsedName name) =>
            name.VersionLabel is { Length: > MediaFile.MaxVersionLabelLength } label ? label[..MediaFile.MaxVersionLabelLength] : name.VersionLabel;
    }
}
