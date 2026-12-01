using MediaManager.Application.Abstractions;
using MediaManager.Application.Scanning.Naming;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Application.Metadata;

/// <summary>
/// Yerel metadata birleştirme (P0 §6, ADR-0033). Bir öğenin bütün kaynakları her seferinde yeniden okunur ve her alan için öncelik
/// sırasıyla ilk değer seçilir:
/// <list type="number">
/// <item>Kullanıcı: kilitli alanlara (<see cref="MediaItem.LockedFields"/>) dokunulmaz.</item>
/// <item>NFO: diskten, salt okunur (<see cref="NfoLocator"/>, <see cref="NfoParser"/>).</item>
/// <item>Gömülü etiketler: <see cref="MediaFile"/> üzerinde saklanan FFprobe değerleri; başlık yalnızca "temiz" ise
/// (<see cref="EmbeddedTitles"/>).</item>
/// <item>Dosya adı ve klasör yapısı: yol yeniden ayrıştırılır (<see cref="MediaPathParser"/>).</item>
/// </list>
/// Böylece sonuç tarama ve analiz işlerinin sırasından bağımsızdır. Tarayıcı yeni, değişen, taşınan ve NFO'su değişen öğeler için;
/// analiz servisi analiz edilen öğeler için çağırır. Çevrimdışı klasördeki NFO okunamaz; öğe NFO'suz birleştirilmez, atlanır.
/// </summary>
public sealed class LocalMetadataService(
    IMediaDbContext db,
    IMediaFileSystem fileSystem,
    IDbWriteGate writeGate,
    TimeProvider timeProvider,
    ILogger<LocalMetadataService> logger)
{
    internal const int ChunkSize = 200;

    /// <summary>Okunacak en büyük NFO (bayt).</summary>
    public const int MaxNfoBytes = NfoParser.MaxCharacters;

    /// <returns>Birleştirilen öğe sayısı.</returns>
    public async Task<int> RefreshAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        var refreshed = 0;
        foreach (var chunk in itemIds.Distinct().Chunk(ChunkSize))
        {
            refreshed += await RefreshChunkAsync(chunk, cancellationToken);
        }

        return refreshed;
    }

    private async Task<int> RefreshChunkAsync(Guid[] ids, CancellationToken cancellationToken)
    {
        var items = await db.MediaItems
            .Include(item => item.Files)
            .Include(item => item.Genres)
            .Include(item => item.Tags)
            .Include(item => item.People)
            .Where(item => ids.Contains(item.Id))
            .ToListAsync(cancellationToken);
        if (items.Count == 0)
        {
            return 0;
        }

        var libraryIds = items.Select(item => item.LibraryId).Distinct().ToList();
        var libraries = await db.MediaLibraries.AsNoTracking().Where(l => libraryIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Kind, cancellationToken);
        var folders = await db.LibraryFolders.AsNoTracking().Where(f => libraryIds.Contains(f.LibraryId)).ToDictionaryAsync(f => f.Id, cancellationToken);
        var containerFiles = await ContainerFilesAsync(items, cancellationToken);

        var sources = new List<(MediaItem Item, Sources Sources)>();
        foreach (var item in items)
        {
            var file = item.Kind is MediaItemKind.Series or MediaItemKind.Season ? containerFiles.GetValueOrDefault(item.Id) : PrimaryFile(item);
            if (file is null || !folders.TryGetValue(file.LibraryFolderId, out var folder) || folder.Status != SourceStatus.Online)
            {
                continue;
            }

            sources.Add((item, Read(item, file, folder, libraries[item.LibraryId])));
        }

        var names = new NameCache(db);
        await names.LoadAsync(sources.Select(s => s.Sources.Nfo).OfType<NfoMetadata>(), cancellationToken);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        foreach (var (item, source) in sources)
        {
            await ApplyAsync(item, source, names, now, cancellationToken);
        }

        await using (await writeGate.AcquireAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return sources.Count;
    }

    /// <summary>Dizi ve sezonun NFO yeri ve dosya adı bilgisi için bölümlerinden biri (mevcut dosyası olan ilk bölüm).</summary>
    private async Task<Dictionary<Guid, MediaFile>> ContainerFilesAsync(List<MediaItem> items, CancellationToken cancellationToken)
    {
        var containerIds = items.Where(item => item.Kind is MediaItemKind.Series or MediaItemKind.Season).Select(item => item.Id).ToList();
        if (containerIds.Count == 0)
        {
            return [];
        }

        var rows = (await (
                from episode in db.MediaItems.AsNoTracking()
                where episode.Kind == MediaItemKind.Episode
                    && ((episode.SeriesId != null && containerIds.Contains(episode.SeriesId.Value))
                        || (episode.ParentId != null && containerIds.Contains(episode.ParentId.Value)))
                from file in episode.Files
                where file.State == MediaFileState.Present
                select new { episode.SeriesId, episode.ParentId, File = file })
            .ToListAsync(cancellationToken))
            .OrderBy(row => row.File.RelativePath, StringComparer.OrdinalIgnoreCase);

        var result = new Dictionary<Guid, MediaFile>();
        foreach (var row in rows)
        {
            if (row.SeriesId is { } seriesId && containerIds.Contains(seriesId))
            {
                result.TryAdd(seriesId, row.File);
            }

            if (row.ParentId is { } seasonId && containerIds.Contains(seasonId))
            {
                result.TryAdd(seasonId, row.File);
            }
        }

        return result;
    }

    private static MediaFile? PrimaryFile(MediaItem item) => MetadataFiles.Primary(item.Files);

    private Sources Read(MediaItem item, MediaFile file, LibraryFolder folder, LibraryKind libraryKind)
    {
        NfoMetadata? nfo = null;
        DateTime? nfoModifiedAt = null;
        foreach (var candidate in NfoLocator.Candidates(item.Kind, file.RelativePath))
        {
            if (fileSystem.GetFile(folder.Path, candidate) is { } entry
                && fileSystem.ReadText(folder.Path, candidate, MaxNfoBytes) is { } text)
            {
                nfo = NfoParser.Parse(text);
                nfoModifiedAt = entry.ModifiedAtUtc;
                if (nfo is null)
                {
                    logger.LogWarning("NFO okunamadı (XML değil veya bozuk): {Folder} / {Path}", folder.Path, candidate);
                }

                break;
            }
        }

        var parsed = MediaPathParser.Parse(file.RelativePath, libraryKind);
        var (title, year, airDate) = item.Kind switch
        {
            MediaItemKind.Season => (string.Empty, null, null),
            MediaItemKind.Episode => (parsed.Episode?.EpisodeTitle ?? string.Empty, (int?)null, parsed.Episode?.AirDate),
            MediaItemKind.Video when item.ExtraType is not null => (parsed.Extra?.Title ?? parsed.Title, null, null),
            _ => (parsed.Title, parsed.Year, (DateOnly?)null),
        };

        var embedded = item.Kind is MediaItemKind.Series or MediaItemKind.Season ? null : file;
        return new Sources(nfo, nfoModifiedAt, embedded, title, year, airDate);
    }

    private async Task ApplyAsync(MediaItem item, Sources source, NameCache names, DateTime now, CancellationToken cancellationToken)
    {
        var nfo = source.Nfo;
        var embedded = source.Embedded;

        if (!item.IsLocked(MetadataField.Title))
        {
            var embeddedTitle = EmbeddedTitles.IsClean(embedded?.EmbeddedTitle) ? embedded!.EmbeddedTitle : null;
            var title = nfo?.Title ?? embeddedTitle ?? source.FileTitle;
            if (title.Length > 0 || item.Kind is MediaItemKind.Season or MediaItemKind.Episode)
            {
                item.Rename(title, item.IsLocked(MetadataField.SortTitle) ? item.SortTitle : nfo?.SortTitle, now);
            }
        }

        Set(MetadataField.OriginalTitle, () => item.SetOriginalTitle(nfo?.OriginalTitle, now));
        Set(MetadataField.Overview, () => item.SetOverview(Truncate(nfo?.Plot ?? embedded?.EmbeddedOverview), now));
        if (item.Kind is not (MediaItemKind.Season or MediaItemKind.Episode))
        {
            Set(MetadataField.Year, () => item.ChangeYear(nfo?.Year ?? embedded?.EmbeddedYear ?? source.FileYear, now));
        }

        Set(MetadataField.PremiereDate, () => item.SetPremiereDate(nfo?.Premiered ?? source.FileAirDate, now));
        Set(MetadataField.PersonalRating, () => item.SetPersonalRating(nfo?.UserRating, now));

        var genreNames = nfo?.Genres is { Count: > 0 } nfoGenres
            ? nfoGenres
            : embedded?.EmbeddedGenres is { } raw ? NfoParser.SplitGenres(raw).ToList() : [];
        Set(MetadataField.Genres, () => item.SetGenres(genreNames.Select(names.Genre), now));
        Set(MetadataField.Tags, () => item.SetTags((nfo?.Tags ?? []).Select(names.Tag), now));
        Set(MetadataField.People, () => item.SetPeople((nfo?.People ?? []).Select(p => (names.Person(p.Name), p.Role, p.Character)), now));
        Set(MetadataField.Countries, () => item.SetCountries((nfo?.Countries ?? []).Select(CountryCodes.Normalize).OfType<string>(), now));

        if (item.Kind == MediaItemKind.Movie && !item.IsLocked(MetadataField.Collections))
        {
            await SyncCollectionAsync(item, nfo?.Collection is { } set ? names.Collection(set, now) : null, cancellationToken);
        }

        item.MarkMetadataRefreshed(source.NfoModifiedAt, now);

        void Set(MetadataField field, Action apply)
        {
            if (!item.IsLocked(field))
            {
                apply();
            }
        }
    }

    /// <summary>Filmin koleksiyon üyeliği NFO'daki <c>&lt;set&gt;</c> ile aynı olur; koleksiyon içinde yıl sırasıyla dizilir.</summary>
    private async Task SyncCollectionAsync(MediaItem item, Collection? wanted, CancellationToken cancellationToken)
    {
        var current = await db.CollectionItems.Where(link => link.MediaItemId == item.Id).ToListAsync(cancellationToken);
        db.CollectionItems.RemoveRange(current.Where(link => link.CollectionId != wanted?.Id));
        if (wanted is not null && current.All(link => link.CollectionId != wanted.Id))
        {
            db.CollectionItems.Add(new CollectionItem(wanted.Id, item.Id, item.Year ?? 0));
        }
    }

    private static string? Truncate(string? value) =>
        value is { Length: > MediaItem.MaxOverviewLength } ? value[..MediaItem.MaxOverviewLength] : value;

    /// <summary>Bir öğenin kaynakları.</summary>
    private sealed record Sources(NfoMetadata? Nfo, DateTime? NfoModifiedAt, MediaFile? Embedded, string FileTitle, int? FileYear, DateOnly? FileAirDate);

    /// <summary>
    /// Tür, etiket, kişi ve koleksiyon kayıtları: ada göre (katlanmış) mevcut kayıt kullanılır, yoksa oluşturulur. Aynı ad bir
    /// birleştirme turunda tek kayda karşılık gelir.
    /// </summary>
    private sealed class NameCache(IMediaDbContext db)
    {
        private readonly Dictionary<string, Genre> _genres = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Tag> _tags = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Person> _people = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Collection> _collections = new(StringComparer.Ordinal);

        public async Task LoadAsync(IEnumerable<NfoMetadata> documents, CancellationToken cancellationToken)
        {
            var list = documents.ToList();
            var genreKeys = Keys(list.SelectMany(d => d.Genres));
            var tagKeys = Keys(list.SelectMany(d => d.Tags));
            var personKeys = Keys(list.SelectMany(d => d.People.Select(p => p.Name)));
            var collectionKeys = Keys(list.Select(d => d.Collection).OfType<string>());

            foreach (var genre in await db.Genres.Where(g => genreKeys.Contains(g.NormalizedName)).ToListAsync(cancellationToken))
            {
                _genres.TryAdd(genre.NormalizedName, genre);
            }

            foreach (var tag in await db.Tags.Where(t => tagKeys.Contains(t.NormalizedName)).ToListAsync(cancellationToken))
            {
                _tags.TryAdd(tag.NormalizedName, tag);
            }

            foreach (var person in await db.People.Where(p => personKeys.Contains(p.NormalizedName)).OrderBy(p => p.Id).ToListAsync(cancellationToken))
            {
                _people.TryAdd(person.NormalizedName, person);
            }

            foreach (var collection in await db.Collections.Where(c => collectionKeys.Contains(c.NormalizedName)).ToListAsync(cancellationToken))
            {
                _collections.TryAdd(collection.NormalizedName, collection);
            }
        }

        public Genre Genre(string name) =>
            GetOrAdd(_genres, name, key => db.Genres.FirstOrDefault(g => g.NormalizedName == key), () => new Genre(name), entity => db.Genres.Add(entity));

        public Tag Tag(string name) =>
            GetOrAdd(_tags, name, key => db.Tags.FirstOrDefault(t => t.NormalizedName == key), () => new Tag(name), entity => db.Tags.Add(entity));

        public Person Person(string name) =>
            GetOrAdd(_people, name, key => db.People.OrderBy(p => p.Id).FirstOrDefault(p => p.NormalizedName == key), () => new Person(name), entity => db.People.Add(entity));

        public Collection Collection(string name, DateTime nowUtc) =>
            GetOrAdd(_collections, name, key => db.Collections.FirstOrDefault(c => c.NormalizedName == key), () => new Collection(name, nowUtc), entity => db.Collections.Add(entity));

        /// <summary>Türler gibi ayrıca gelen adlar da (gömülü etiket) önceden yüklenmemiş olabilir; o durumda veritabanına bakılır.</summary>
        private static T GetOrAdd<T>(Dictionary<string, T> cache, string name, Func<string, T?> find, Func<T> create, Action<T> add)
            where T : NamedEntity
        {
            var key = NamedEntity.Normalize(name);
            if (cache.TryGetValue(key, out var existing))
            {
                return existing;
            }

            var stored = find(key);
            if (stored is null)
            {
                stored = create();
                add(stored);
            }

            cache[key] = stored;
            return stored;
        }

        private static List<string> Keys(IEnumerable<string> names) =>
            names.Where(name => !string.IsNullOrWhiteSpace(name)).Select(NamedEntity.Normalize).Distinct(StringComparer.Ordinal).ToList();
    }
}
