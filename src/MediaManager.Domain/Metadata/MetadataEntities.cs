using MediaManager.Domain.Common;

namespace MediaManager.Domain.Metadata;

/// <summary>
/// Kullanıcının kilitleyebildiği metadata alanları (Database-Design §3.3 <c>LockedFields</c>). Kilitli alan yerel kaynaklardan (NFO,
/// gömülü etiket, dosya adı) yeniden okunduğunda ezilmez (P0 §6). Değerler veritabanında bayrak olarak saklanır; değiştirilmez.
/// </summary>
[Flags]
public enum MetadataField
{
    None = 0,
    Title = 1,
    OriginalTitle = 2,
    SortTitle = 4,
    Overview = 8,
    Year = 16,
    PremiereDate = 32,
    Genres = 64,
    Tags = 128,
    People = 256,
    PersonalRating = 512,
    ContentRating = 1024,
    Language = 2048,
    Countries = 4096,
    Collections = 8192,
    Artwork = 16384,
}

/// <summary>Kişinin içerikteki görevi. Değerler veritabanında saklanır; değiştirilmez.</summary>
public enum PersonRole
{
    Actor = 1,
    Director = 2,
    Writer = 3,
    Producer = 4,
    Other = 9,
}

/// <summary>Tür, etiket ve koleksiyon gibi adla tanınan kayıtların ortak kuralı: ad kırpılır, <see cref="TextFolding"/> ile tekilleşir.</summary>
public abstract class NamedEntity
{
    public const int MaxNameLength = 200;

    protected NamedEntity()
    {
        Name = string.Empty;
        NormalizedName = string.Empty;
    }

    protected NamedEntity(string name)
        : this()
    {
        Id = Guid.CreateVersion7();
        Name = ValidName(name);
        NormalizedName = Normalize(Name);
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    /// <summary>Benzersizlik ve arama anahtarı (Türkçe karakterlerden ve büyük/küçük harften bağımsız).</summary>
    public string NormalizedName { get; private set; }

    /// <summary>Adın tekilleştirme anahtarı; kayıt aramak için kullanılır.</summary>
    public static string Normalize(string name) => TextFolding.Fold(name.Trim());

    private static string ValidName(string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxNameLength)
        {
            throw new DomainException($"Ad 1–{MaxNameLength} karakter olmalıdır.");
        }

        return trimmed;
    }
}

/// <summary>Tür (Database-Design §3.5).</summary>
public sealed class Genre : NamedEntity
{
    private Genre()
    {
    }

    public Genre(string name)
        : base(name)
    {
    }
}

/// <summary>Serbest etiket (Database-Design §3.5).</summary>
public sealed class Tag : NamedEntity
{
    private Tag()
    {
    }

    public Tag(string name)
        : base(name)
    {
    }
}

/// <summary>Kişi: oyuncu, yönetmen, yazar … Aynı adlı farklı kişilere izin verilir; yerel taramada ada göre eşleştirilir.</summary>
public sealed class Person : NamedEntity
{
    private Person()
    {
    }

    public Person(string name)
        : base(name)
    {
    }
}

/// <summary>Koleksiyon (film serisi; NFO <c>&lt;set&gt;</c>). Üyelik <see cref="CollectionItem"/> ile tutulur.</summary>
public sealed class Collection : NamedEntity
{
    private Collection()
    {
    }

    public Collection(string name, DateTime nowUtc)
        : base(name) => CreatedAt = nowUtc;

    public DateTime CreatedAt { get; private set; }
}

/// <summary>Koleksiyon üyeliği.</summary>
public sealed class CollectionItem
{
    private CollectionItem()
    {
    }

    public CollectionItem(Guid collectionId, Guid mediaItemId, int sortOrder)
    {
        CollectionId = collectionId;
        MediaItemId = mediaItemId;
        SortOrder = sortOrder;
    }

    public Guid CollectionId { get; private set; }

    public Guid MediaItemId { get; private set; }

    public int SortOrder { get; private set; }
}

/// <summary>İçerikteki kişi ve görevi (Database-Design §3.5 <c>MediaPerson</c>).</summary>
public sealed class MediaPerson
{
    public const int MaxCharacterLength = 200;

    private MediaPerson()
    {
    }

    public MediaPerson(Guid mediaItemId, Guid personId, PersonRole role, string? characterName, int sortOrder)
    {
        Id = Guid.CreateVersion7();
        MediaItemId = mediaItemId;
        PersonId = personId;
        Role = role;
        CharacterName = characterName?.Trim() is { Length: > 0 } character
            ? character.Length > MaxCharacterLength ? character[..MaxCharacterLength] : character
            : null;
        SortOrder = sortOrder;
    }

    public Guid Id { get; private set; }

    public Guid MediaItemId { get; private set; }

    public Guid PersonId { get; private set; }

    public PersonRole Role { get; private set; }

    /// <summary>Oyuncunun canlandırdığı karakter.</summary>
    public string? CharacterName { get; private set; }

    public int SortOrder { get; private set; }
}

/// <summary>İçeriğin yapım ülkesi: ISO 3166-1 alpha-2 kodu (ADR-0033).</summary>
public sealed class ItemCountry
{
    private ItemCountry()
    {
        Code = string.Empty;
    }

    public ItemCountry(string code)
    {
        if (code is not { Length: 2 } || !code.All(char.IsAsciiLetterUpper))
        {
            throw new DomainException($"Ülke kodu iki büyük harfli ISO 3166-1 kodu olmalıdır: {code}");
        }

        Code = code;
    }

    public string Code { get; private set; }
}
