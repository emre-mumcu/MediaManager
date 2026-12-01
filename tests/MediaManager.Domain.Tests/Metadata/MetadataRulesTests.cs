using MediaManager.Domain.Common;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;

namespace MediaManager.Domain.Tests.Metadata;

/// <summary>Metadata alanlarının kuralları (İB 6.5a).</summary>
public sealed class MetadataRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Names_are_trimmed_and_folded_for_turkish_insensitive_matching()
    {
        var genre = new Genre("  Bilim Kurgu ");

        Assert.Equal(("Bilim Kurgu", "bilim kurgu"), (genre.Name, genre.NormalizedName));
        Assert.Equal(new Genre("BİLİM KURGU").NormalizedName, new Tag("bilim kurgu").NormalizedName);
        Assert.Throws<DomainException>(() => new Person(" "));
        Assert.Throws<DomainException>(() => new Tag(new string('a', NamedEntity.MaxNameLength + 1)));
    }

    [Fact]
    public void Item_metadata_values_are_validated()
    {
        var movie = new Movie(Guid.CreateVersion7(), "Film", 2010, Now);

        Assert.Throws<DomainException>(() => movie.SetPersonalRating(11, Now));
        Assert.Throws<DomainException>(() => movie.SetOriginalLanguage("TR", Now));
        Assert.Throws<DomainException>(() => movie.SetCountries(["tr"], Now));
        Assert.Throws<DomainException>(() => movie.SetOverview(new string('a', MediaItem.MaxOverviewLength + 1), Now));

        movie.SetPersonalRating(8, Now);
        movie.SetOriginalLanguage("tur", Now);
        movie.SetCountries(["TR", "TR", "DE"], Now);
        movie.Rename("The Film", "Film, The", Now);
        Assert.Equal((8, "tur", "Film, The"), (movie.PersonalRating, movie.OriginalLanguage, movie.SortTitle));
        Assert.Equal(["TR", "DE"], movie.Countries.Select(c => c.Code));
    }

    [Fact]
    public void Locks_are_bit_flags_and_people_are_ordered_once_per_role()
    {
        var movie = new Movie(Guid.CreateVersion7(), "Film", 2010, Now);
        movie.SetLockedFields(MetadataField.Title | MetadataField.Genres, Now);
        var person = new Person("Kişi");

        movie.SetPeople([(person, PersonRole.Actor, "A"), (person, PersonRole.Actor, "B"), (person, PersonRole.Director, null)], Now);

        Assert.True(movie.IsLocked(MetadataField.Title));
        Assert.True(movie.IsLocked(MetadataField.Genres));
        Assert.False(movie.IsLocked(MetadataField.Overview));
        Assert.False(movie.IsLocked(MetadataField.None));
        Assert.Equal([(PersonRole.Actor, "A", 0), (PersonRole.Director, (string?)null, 1)], movie.People.Select(p => (p.Role, p.CharacterName, p.SortOrder)));
    }
}
