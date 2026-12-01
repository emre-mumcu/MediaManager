using MediaManager.Application.Abstractions;
using MediaManager.Application.Scanning.Naming;
using MediaManager.Application.Security;
using MediaManager.Domain.Common;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Metadata;

/// <summary>Oyuncu satırı: ad ve isteğe bağlı karakter.</summary>
public sealed record ActorLine(string Name, string? Character);

/// <summary>
/// Düzenleme formunun değerleri (İB 6.5b). Listeler boşsa alan boştur. <c>OriginalLanguage</c> ve <c>Countries</c> kod veya ad
/// olabilir (<c>tur</c>, <c>Türkçe</c>; <c>TR</c>, <c>Türkiye</c>); servis koda çevirir. <c>Locks</c> kullanıcının kilitli bıraktığı
/// alanlardır; değişen alanlar ayrıca otomatik kilitlenir.
/// </summary>
public sealed record MetadataValues(
    string Title,
    string? SortTitle,
    string? OriginalTitle,
    string? Overview,
    int? Year,
    DateOnly? PremiereDate,
    int? PersonalRating,
    string? OriginalLanguage,
    IReadOnlyList<string> Countries,
    IReadOnlyList<string> Genres,
    IReadOnlyList<string> Tags,
    IReadOnlyList<ActorLine> Actors,
    IReadOnlyList<string> Directors,
    IReadOnlyList<string> Writers,
    IReadOnlyList<string> Producers,
    MetadataField Locks)
{
    /// <summary>Öğenin kendi yaş sınırı (İB 6.7); <see langword="null"/> üst öğeye veya kütüphane varsayılanına bırakır (ADR-0015).</summary>
    public Guid? ContentRatingId { get; init; }
}

/// <summary>Yaş sınırı seçeneği (İB 6.7); <c>null</c> seçim kütüphane varsayılanı demektir.</summary>
public sealed record ContentRatingOption(Guid Id, string Code, int MinAge);

/// <summary>Düzenleme formu için öğenin güncel durumu. <c>Version</c> eşzamanlı değişikliği yakalamak için forma taşınır.</summary>
public sealed record MetadataEditState(Guid ItemId, MediaItemKind Kind, Guid LibraryId, Guid? SeriesId, int Version, MetadataValues Values);

/// <summary>Düzenleme hatası; arayüz kendi dilinde gösterir (ADR-0031).</summary>
public enum MetadataEditError
{
    NotFound,
    Forbidden,

    /// <summary>Öğe form açıldıktan sonra değişti (başka bir düzenleme veya tarama); form yeniden yüklenmeli.</summary>
    Conflict,

    /// <summary>Alan değeri geçersiz (uzunluk, aralık); <c>Detail</c> alanın adıdır.</summary>
    Invalid,

    /// <summary>Tanınmayan dil; <c>Detail</c> girilen değerdir.</summary>
    UnknownLanguage,

    /// <summary>Tanınmayan ülke; <c>Detail</c> girilen değerdir.</summary>
    UnknownCountry,

    /// <summary>Toplu işlem için ad boş.</summary>
    NameRequired,
}

public sealed record MetadataEditResult(bool Succeeded, MetadataEditError? Error = null, string? Detail = null, int Affected = 0)
{
    public static MetadataEditResult Ok(int affected = 1) => new(true, Affected: affected);

    public static MetadataEditResult Fail(MetadataEditError error, string? detail = null) => new(false, error, detail);
}

/// <summary>Toplu düzenleme işlemi (İB 6.5b, kullanıcı kararı).</summary>
public enum BulkMetadataAction
{
    AddGenre,
    RemoveGenre,
    AddTag,
    RemoveTag,
    AddToCollection,
    RemoveFromCollection,

    /// <summary>Yaş sınırını ad alanındaki koda (<c>7+</c>) ayarlar (İB 6.7).</summary>
    SetContentRating,

    /// <summary>Öğenin kendi yaş sınırını kaldırır; kütüphane varsayılanı geçerli olur. Ad alanı kullanılmaz.</summary>
    ClearContentRating,
}

/// <summary>
/// Elle metadata düzenleme (P0 §6, İB 6.5b). Yetki: SuperAdmin, Admin ve erişebildiği kütüphanelerde FamilyAdmin
/// (<see cref="UserAccessContext.CanEditMetadata"/>; Architecture §5.5 K2). Öğe yalnızca kullanıcının görebildiği öğelerden aranır
/// (ADR-0015).
/// <list type="bullet">
/// <item>Değişen alanlar otomatik kilitlenir; yerel kaynaklar (NFO, gömülü etiket, dosya adı) onları bir daha ezmez.</item>
/// <item>Kilidi kaldırılan alan hemen yerel kaynağına döner (<see cref="LocalMetadataService"/>).</item>
/// <item>Form açıldıktan sonra öğe değiştiyse (sürüm farklı) kayıt reddedilir.</item>
/// </list>
/// </summary>
public sealed class MetadataEditService(IMediaDbContext db, MediaAccess access, LocalMetadataService localMetadata, TimeProvider timeProvider)
{
    /// <summary>Toplu düzenlemede tek seferde işlenen en fazla öğe.</summary>
    public const int MaxBulkItems = 1000;

    /// <summary>Formda düzenlenen alanlar; formda olmayan alanların (koleksiyon, kapak) kilitleri olduğu gibi kalır.</summary>
    public const MetadataField FormFields = MetadataField.Title | MetadataField.SortTitle | MetadataField.OriginalTitle | MetadataField.Overview
        | MetadataField.Year | MetadataField.PremiereDate | MetadataField.Genres | MetadataField.Tags | MetadataField.People
        | MetadataField.PersonalRating | MetadataField.ContentRating | MetadataField.Language | MetadataField.Countries;

    public async Task<bool> CanEditAsync(CancellationToken cancellationToken) =>
        (await access.GetContextAsync(cancellationToken)).CanEditMetadata;

    /// <summary>Seçilebilir yaş sınırları, küçükten büyüğe.</summary>
    public async Task<IReadOnlyList<ContentRatingOption>> ListRatingsAsync(CancellationToken cancellationToken) =>
        await db.ContentRatings.AsNoTracking().OrderBy(r => r.SortOrder).Select(r => new ContentRatingOption(r.Id, r.Code, r.MinAge)).ToListAsync(cancellationToken);

    public async Task<MetadataEditState?> GetAsync(Guid itemId, CancellationToken cancellationToken)
    {
        if (!await CanEditAsync(cancellationToken) || await LoadAsync(itemId, cancellationToken) is not { } item)
        {
            return null;
        }

        var people = await PeopleAsync(item, cancellationToken);
        return new MetadataEditState(item.Id, item.Kind, item.LibraryId, item.SeriesId, item.Version, new MetadataValues(
            item.Title,
            item.SortTitle == MediaItem.ToSortTitle(item.Title) ? null : item.SortTitle,
            item.OriginalTitle,
            item.Overview,
            item.Year,
            item.PremiereDate,
            item.PersonalRating,
            item.OriginalLanguage,
            item.Countries.Select(c => c.Code).ToList(),
            item.Genres.Select(g => g.Name).Order(StringComparer.CurrentCulture).ToList(),
            item.Tags.Select(t => t.Name).Order(StringComparer.CurrentCulture).ToList(),
            people.Where(p => p.Role == PersonRole.Actor).Select(p => new ActorLine(p.Name, p.Character)).ToList(),
            Names(people, PersonRole.Director),
            Names(people, PersonRole.Writer),
            Names(people, PersonRole.Producer),
            item.LockedFields) { ContentRatingId = item.ContentRatingId });
    }

    /// <param name="itemId">Öğe.</param>
    /// <param name="version">Formun açıldığı andaki sürüm.</param>
    /// <param name="values">Yeni değerler ve kullanıcının kilitleri.</param>
    /// <param name="cancellationToken">İptal.</param>
    public async Task<MetadataEditResult> SaveAsync(Guid itemId, int version, MetadataValues values, CancellationToken cancellationToken)
    {
        if (!await CanEditAsync(cancellationToken))
        {
            return MetadataEditResult.Fail(MetadataEditError.Forbidden);
        }

        if (await LoadAsync(itemId, cancellationToken) is not { } item)
        {
            return MetadataEditResult.Fail(MetadataEditError.NotFound);
        }

        if (item.Version != version)
        {
            return MetadataEditResult.Fail(MetadataEditError.Conflict);
        }

        if (Validate(values, item.Kind) is { } invalid)
        {
            return MetadataEditResult.Fail(MetadataEditError.Invalid, invalid.ToString());
        }

        if (values.ContentRatingId is { } ratingId && !await db.ContentRatings.AnyAsync(r => r.Id == ratingId, cancellationToken))
        {
            return MetadataEditResult.Fail(MetadataEditError.Invalid, nameof(MetadataField.ContentRating));
        }

        string? language = null;
        if (!string.IsNullOrWhiteSpace(values.OriginalLanguage) && (language = LanguageCodes.Normalize(values.OriginalLanguage)) is null)
        {
            return MetadataEditResult.Fail(MetadataEditError.UnknownLanguage, values.OriginalLanguage);
        }

        var countries = new List<string>();
        foreach (var country in values.Countries.Where(c => !string.IsNullOrWhiteSpace(c)))
        {
            if (CountryCodes.Normalize(country) is not { } code)
            {
                return MetadataEditResult.Fail(MetadataEditError.UnknownCountry, country);
            }

            countries.Add(code);
        }

        var current = await GetAsync(itemId, cancellationToken);
        var before = current!.Values;
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var names = new MetadataNames(db);
        var changed = MetadataField.None;
        try
        {
            if (!string.Equals(values.Title.Trim(), before.Title, StringComparison.Ordinal)
                || !string.Equals(Clean(values.SortTitle), before.SortTitle, StringComparison.Ordinal))
            {
                item.Rename(values.Title, Clean(values.SortTitle), now);
                changed |= !string.Equals(values.Title.Trim(), before.Title, StringComparison.Ordinal) ? MetadataField.Title : MetadataField.None;
                changed |= !string.Equals(Clean(values.SortTitle), before.SortTitle, StringComparison.Ordinal) ? MetadataField.SortTitle : MetadataField.None;
            }

            changed |= Apply(MetadataField.OriginalTitle, Clean(values.OriginalTitle) != before.OriginalTitle, () => item.SetOriginalTitle(values.OriginalTitle, now));
            changed |= Apply(MetadataField.Overview, Clean(values.Overview) != before.Overview, () => item.SetOverview(values.Overview, now));
            changed |= Apply(MetadataField.Year, values.Year != before.Year, () => item.ChangeYear(values.Year, now));
            changed |= Apply(MetadataField.PremiereDate, values.PremiereDate != before.PremiereDate, () => item.SetPremiereDate(values.PremiereDate, now));
            changed |= Apply(MetadataField.PersonalRating, values.PersonalRating != before.PersonalRating, () => item.SetPersonalRating(values.PersonalRating, now));
            changed |= Apply(MetadataField.ContentRating, values.ContentRatingId != before.ContentRatingId, () => item.SetContentRating(values.ContentRatingId, now));
            changed |= Apply(MetadataField.Language, language != before.OriginalLanguage, () => item.SetOriginalLanguage(language, now));
            changed |= Apply(MetadataField.Countries, !countries.ToHashSet(StringComparer.Ordinal).SetEquals(before.Countries),
                () => item.SetCountries(countries, now));
            changed |= Apply(MetadataField.Genres, !SameNames(values.Genres, before.Genres), () => item.SetGenres(Distinct(values.Genres).Select(names.Genre), now));
            changed |= Apply(MetadataField.Tags, !SameNames(values.Tags, before.Tags), () => item.SetTags(Distinct(values.Tags).Select(names.Tag), now));

            var people = Credits(values);
            if (!people.Select(Key).SequenceEqual(Credits(before).Select(Key), StringComparer.Ordinal))
            {
                item.SetPeople(people.Select(p => (names.Person(p.Name), p.Role, p.Character)), now);
                changed |= MetadataField.People;
            }
        }
        catch (DomainException)
        {
            // Doğrulama yukarıda yapıldı; buraya gelen ihlal beklenmez. Ayrıntı kullanıcıya gösterilmez (ADR-0031).
            return MetadataEditResult.Fail(MetadataEditError.Invalid);
        }

        // Değişen alanlar kilitlenir; kilidi kaldırılan (ve değişmeyen) alanlar yerel kaynağa döner.
        var locks = ((values.Locks | changed) & FormFields) | (before.Locks & ~FormFields);
        var released = before.Locks & ~locks;
        item.SetLockedFields(locks, now);
        await db.SaveChangesAsync(cancellationToken);

        if (released != MetadataField.None)
        {
            await localMetadata.RefreshAsync([itemId], cancellationToken);
        }

        return MetadataEditResult.Ok();
    }

    /// <summary>
    /// Toplu düzenleme (İB 6.5b): seçilen öğelere tür, etiket veya koleksiyon ekler ya da çıkarır; ilgili alan kilitlenir. Kullanıcının
    /// göremediği öğeler sessizce atlanır.
    /// </summary>
    /// <returns>Değişen öğe sayısı <see cref="MetadataEditResult.Affected"/> içindedir.</returns>
    public async Task<MetadataEditResult> BulkAsync(IReadOnlyCollection<Guid> itemIds, BulkMetadataAction action, string name, CancellationToken cancellationToken)
    {
        if (!await CanEditAsync(cancellationToken))
        {
            return MetadataEditResult.Fail(MetadataEditError.Forbidden);
        }

        if (string.IsNullOrWhiteSpace(name) && action != BulkMetadataAction.ClearContentRating)
        {
            return MetadataEditResult.Fail(MetadataEditError.NameRequired);
        }

        var ids = itemIds.Distinct().Take(MaxBulkItems).ToList();
        var visible = await (await access.ItemsAsync(cancellationToken)).Where(i => ids.Contains(i.Id)).Select(i => i.Id).ToListAsync(cancellationToken);
        var items = await db.MediaItems.Include(i => i.Genres).Include(i => i.Tags).Where(i => visible.Contains(i.Id)).ToListAsync(cancellationToken);
        var names = new MetadataNames(db);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var key = NamedEntity.Normalize(name);
        var affected = 0;
        try
        {
            switch (action)
            {
                case BulkMetadataAction.AddGenre or BulkMetadataAction.RemoveGenre:
                {
                    var genre = action == BulkMetadataAction.AddGenre ? names.Genre(name) : null;
                    foreach (var item in items)
                    {
                        var next = genre is not null ? item.Genres.Append(genre) : item.Genres.Where(g => g.NormalizedName != key);
                        affected += Change(item, MetadataField.Genres, item.Genres.ToList(), list => item.SetGenres(list, now), next.ToList(), now);
                    }

                    break;
                }

                case BulkMetadataAction.AddTag or BulkMetadataAction.RemoveTag:
                {
                    var tag = action == BulkMetadataAction.AddTag ? names.Tag(name) : null;
                    foreach (var item in items)
                    {
                        var next = tag is not null ? item.Tags.Append(tag) : item.Tags.Where(t => t.NormalizedName != key);
                        affected += Change(item, MetadataField.Tags, item.Tags.ToList(), list => item.SetTags(list, now), next.ToList(), now);
                    }

                    break;
                }

                case BulkMetadataAction.SetContentRating or BulkMetadataAction.ClearContentRating:
                {
                    Guid? ratingId = null;
                    if (action == BulkMetadataAction.SetContentRating
                        && (ratingId = await db.ContentRatings.Where(r => r.Code == name.Trim()).Select(r => (Guid?)r.Id).FirstOrDefaultAsync(cancellationToken)) is null)
                    {
                        return MetadataEditResult.Fail(MetadataEditError.Invalid, nameof(MetadataField.ContentRating));
                    }

                    foreach (var item in items.Where(i => i.ContentRatingId != ratingId))
                    {
                        item.SetContentRating(ratingId, now);
                        item.SetLockedFields(item.LockedFields | MetadataField.ContentRating, now);
                        affected++;
                    }

                    break;
                }

                default:
                    affected = await BulkCollectionAsync(items, action == BulkMetadataAction.AddToCollection, name, names, now, cancellationToken);
                    break;
            }
        }
        catch (DomainException)
        {
            return MetadataEditResult.Fail(MetadataEditError.Invalid, nameof(MetadataField.Genres));
        }

        await db.SaveChangesAsync(cancellationToken);
        return MetadataEditResult.Ok(affected);
    }

    private async Task<int> BulkCollectionAsync(List<MediaItem> items, bool add, string name, MetadataNames names, DateTime now, CancellationToken cancellationToken)
    {
        var key = NamedEntity.Normalize(name);
        var collection = add ? names.Collection(name, now) : await db.Collections.FirstOrDefaultAsync(c => c.NormalizedName == key, cancellationToken);
        if (collection is null)
        {
            return 0;
        }

        var itemIds = items.Select(i => i.Id).ToList();
        var members = await db.CollectionItems.Where(c => c.CollectionId == collection.Id && itemIds.Contains(c.MediaItemId)).ToListAsync(cancellationToken);
        var affected = 0;
        foreach (var item in items)
        {
            var member = members.FirstOrDefault(m => m.MediaItemId == item.Id);
            if (add && member is null)
            {
                db.CollectionItems.Add(new CollectionItem(collection.Id, item.Id, item.Year ?? 0));
            }
            else if (!add && member is not null)
            {
                db.CollectionItems.Remove(member);
            }
            else
            {
                continue;
            }

            item.SetLockedFields(item.LockedFields | MetadataField.Collections, now);
            affected++;
        }

        return affected;
    }

    private static int Change<T>(MediaItem item, MetadataField field, IReadOnlyCollection<T> current, Action<IEnumerable<T>> set, List<T> next, DateTime now)
        where T : NamedEntity
    {
        if (next.Select(e => e.NormalizedName).ToHashSet(StringComparer.Ordinal).SetEquals(current.Select(e => e.NormalizedName)))
        {
            return 0;
        }

        set(next);
        item.SetLockedFields(item.LockedFields | field, now);
        return 1;
    }

    private async Task<MediaItem?> LoadAsync(Guid itemId, CancellationToken cancellationToken)
    {
        if (!await (await access.ItemsAsync(cancellationToken)).AnyAsync(i => i.Id == itemId, cancellationToken))
        {
            return null;
        }

        return await db.MediaItems.Include(i => i.Genres).Include(i => i.Tags).Include(i => i.People).SingleAsync(i => i.Id == itemId, cancellationToken);
    }

    private async Task<List<(string Name, PersonRole Role, string? Character)>> PeopleAsync(MediaItem item, CancellationToken cancellationToken)
    {
        var personIds = item.People.Select(p => p.PersonId).ToList();
        var persons = await db.People.AsNoTracking().Where(p => personIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
        return item.People.OrderBy(p => p.SortOrder).Select(p => (persons[p.PersonId], p.Role, p.CharacterName)).ToList();
    }

    private static List<string> Names(List<(string Name, PersonRole Role, string? Character)> people, PersonRole role) =>
        people.Where(p => p.Role == role).Select(p => p.Name).ToList();

    /// <summary>Formdaki kişiler domain sırasıyla: oyuncular, yönetmen, senaryo, yapımcı.</summary>
    private static List<(string Name, PersonRole Role, string? Character)> Credits(MetadataValues values) =>
        values.Actors.Where(a => !string.IsNullOrWhiteSpace(a.Name)).Select(a => (a.Name.Trim(), PersonRole.Actor, Clean(a.Character)))
            .Concat(Distinct(values.Directors).Select(n => (n, PersonRole.Director, (string?)null)))
            .Concat(Distinct(values.Writers).Select(n => (n, PersonRole.Writer, (string?)null)))
            .Concat(Distinct(values.Producers).Select(n => (n, PersonRole.Producer, (string?)null)))
            .ToList();

    private static string Key((string Name, PersonRole Role, string? Character) person) =>
        $"{(int)person.Role}|{NamedEntity.Normalize(person.Name)}|{person.Character}";

    private static MetadataField Apply(MetadataField field, bool changed, Action apply)
    {
        if (!changed)
        {
            return MetadataField.None;
        }

        apply();
        return field;
    }

    private static bool SameNames(IEnumerable<string> a, IEnumerable<string> b) =>
        Distinct(a).Select(NamedEntity.Normalize).Order(StringComparer.Ordinal)
            .SequenceEqual(Distinct(b).Select(NamedEntity.Normalize).Order(StringComparer.Ordinal), StringComparer.Ordinal);

    private static List<string> Distinct(IEnumerable<string> names) =>
        names.Select(n => n.Trim()).Where(n => n.Length > 0).DistinctBy(NamedEntity.Normalize, StringComparer.Ordinal).ToList();

    /// <summary>Alan sınırları (Domain kurallarıyla aynı); ilk geçersiz alan döner.</summary>
    private static MetadataField? Validate(MetadataValues values, MediaItemKind kind)
    {
        var title = values.Title?.Trim() ?? string.Empty;
        if ((title.Length == 0 && kind is not (MediaItemKind.Season or MediaItemKind.Episode)) || title.Length > MediaItem.MaxTitleLength)
        {
            return MetadataField.Title;
        }

        return values switch
        {
            { SortTitle.Length: > MediaItem.MaxTitleLength } => MetadataField.SortTitle,
            { OriginalTitle.Length: > MediaItem.MaxTitleLength } => MetadataField.OriginalTitle,
            { Overview.Length: > MediaItem.MaxOverviewLength } => MetadataField.Overview,
            { Year: < 1880 or > 2200 } => MetadataField.Year,
            { PersonalRating: < 1 or > 10 } => MetadataField.PersonalRating,
            _ when values.Genres.Any(TooLong) => MetadataField.Genres,
            _ when values.Tags.Any(TooLong) => MetadataField.Tags,
            _ when values.Actors.Select(a => a.Name).Concat(values.Directors).Concat(values.Writers).Concat(values.Producers).Any(TooLong) => MetadataField.People,
            _ => null,
        };

        static bool TooLong(string name) => name.Trim().Length > NamedEntity.MaxNameLength;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
