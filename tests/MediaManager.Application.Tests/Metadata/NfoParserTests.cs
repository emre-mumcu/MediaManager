using MediaManager.Application.Metadata;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;

namespace MediaManager.Application.Tests.Metadata;

/// <summary>NFO ayrıştırma, gömülü başlık, ülke kodları ve NFO yerleri (İB 6.5a, ADR-0033).</summary>
public sealed class NfoParserTests
{
    [Fact]
    public void Movie_nfo_fields_are_read()
    {
        const string nfo = """
            <?xml version="1.0" encoding="utf-8" standalone="yes"?>
            <movie>
              <title>Babam ve Oğlum</title>
              <originaltitle>Babam ve Oğlum</originaltitle>
              <sorttitle>Babam ve Oglum</sorttitle>
              <year>2005</year>
              <premiered>2005-11-18</premiered>
              <plot>Bir baba ile oğlunun hikâyesi.</plot>
              <userrating>9</userrating>
              <genre>Dram / Aile</genre>
              <genre>Dram</genre>
              <tag>Türk sineması</tag>
              <country>Türkiye</country>
              <set><name>Çağan Irmak</name></set>
              <director>Çağan Irmak</director>
              <credits>Çağan Irmak</credits>
              <actor><name>Hümeyra</name><role>Nuri Hanım</role><order>2</order></actor>
              <actor><name>Fikret Kuşkan</name><role>Sadık</role><order>0</order></actor>
              <actor><name>Çetin Tekindor</name><role>Hüseyin</role><order>1</order></actor>
            </movie>
            """;

        var parsed = NfoParser.Parse(nfo);

        Assert.NotNull(parsed);
        Assert.Equal(("Babam ve Oğlum", "Babam ve Oglum", 2005, new DateOnly(2005, 11, 18), 9), (parsed.Title, parsed.SortTitle, parsed.Year, parsed.Premiered, parsed.UserRating));
        Assert.Equal("Bir baba ile oğlunun hikâyesi.", parsed.Plot);
        Assert.Equal(["Dram", "Aile"], parsed.Genres);
        Assert.Equal(["Türk sineması"], parsed.Tags);
        Assert.Equal(["Türkiye"], parsed.Countries);
        Assert.Equal("Çağan Irmak", parsed.Collection);
        Assert.Equal(
            new[] { ("Fikret Kuşkan", PersonRole.Actor, "Sadık"), ("Çetin Tekindor", PersonRole.Actor, "Hüseyin"), ("Hümeyra", PersonRole.Actor, "Nuri Hanım") },
            parsed.People.Where(p => p.Role == PersonRole.Actor).Select(p => (p.Name, p.Role, p.Character!)));
        Assert.Contains(parsed.People, p => p is { Name: "Çağan Irmak", Role: PersonRole.Director });
        Assert.Contains(parsed.People, p => p is { Name: "Çağan Irmak", Role: PersonRole.Writer });
    }

    [Fact]
    public void Episode_nfo_with_aired_date_and_plain_set_name()
    {
        var parsed = NfoParser.Parse("<episodedetails><title>Pilot</title><aired>2015-03-01</aired><set>Seri</set></episodedetails>");

        Assert.Equal(("Pilot", 2015, new DateOnly(2015, 3, 1), "Seri"), (parsed!.Title, parsed.Year, parsed.Premiered, parsed.Collection));
    }

    [Theory]
    [InlineData("https://www.imdb.com/title/tt0000000/")]
    [InlineData("<movie><title>Bozuk</movie>")]
    [InlineData("")]
    public void Url_only_or_broken_nfo_is_ignored(string text) => Assert.Null(NfoParser.Parse(text));

    [Fact]
    public void Text_before_the_xml_is_skipped()
    {
        Assert.Equal("Film", NfoParser.Parse("https://www.imdb.com/title/tt1\r\n<movie><title>Film</title></movie>")!.Title);
    }

    /// <summary>XXE: DTD ve dış varlıklar reddedilir; dosya sistemi okunmaz.</summary>
    [Fact]
    public void Document_type_definitions_and_external_entities_are_rejected()
    {
        const string xxe = """
            <?xml version="1.0"?>
            <!DOCTYPE movie [ <!ENTITY secret SYSTEM "file:///c:/windows/win.ini"> ]>
            <movie><title>&secret;</title></movie>
            """;

        Assert.Null(NfoParser.Parse(xxe));
    }

    [Theory]
    [InlineData("Babam ve Oğlum", true)]
    [InlineData("Mr. Robot", true)]
    [InlineData("Amélie", true)]
    [InlineData("Film.2010.1080p.BluRay.x264-GRP", false)]
    [InlineData("Film 2010 1080p WEB-DL", false)]
    [InlineData("www.ornek-site.com", false)]
    [InlineData("http://ornek.com/film", false)]
    [InlineData("film.mkv", false)]
    [InlineData("The.Matrix.1999", false)]
    [InlineData("bir_film_adi", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void Embedded_title_is_used_only_when_clean(string? title, bool clean) => Assert.Equal(clean, EmbeddedTitles.IsClean(title));

    [Theory]
    [InlineData("Turkey", "TR")]
    [InlineData("Türkiye", "TR")]
    [InlineData("TÜRKİYE", "TR")]
    [InlineData("Deutschland", "DE")]
    [InlineData("Germany", "DE")]
    [InlineData("USA", "US")]
    [InlineData("United States", "US")]
    [InlineData("UK", "GB")]
    [InlineData("fr", "FR")]
    [InlineData("Atlantis", null)]
    [InlineData("", null)]
    public void Country_names_map_to_iso_codes_offline(string name, string? expected) => Assert.Equal(expected, CountryCodes.Normalize(name));

    [Theory]
    [InlineData(MediaItemKind.Movie, @"Film (2010)\Film (2010) - 4K.mkv", new[] { @"Film (2010)\Film (2010) - 4K.nfo", @"Film (2010)\movie.nfo" })]
    [InlineData(MediaItemKind.Movie, @"Film (2010).mkv", new[] { "Film (2010).nfo" })]
    [InlineData(MediaItemKind.Episode, @"Dizi\Season 01\Dizi S01E01.mkv", new[] { @"Dizi\Season 01\Dizi S01E01.nfo" })]
    [InlineData(MediaItemKind.Series, @"Dizi\Season 01\Dizi S01E01.mkv", new[] { @"Dizi\tvshow.nfo" })]
    [InlineData(MediaItemKind.Season, @"Dizi\Season 01\Dizi S01E01.mkv", new[] { @"Dizi\Season 01\season.nfo" })]
    [InlineData(MediaItemKind.Season, @"Dizi\Dizi S01E01.mkv", new string[0])]
    [InlineData(MediaItemKind.Series, @"Dizi S01E01.mkv", new string[0])]
    public void Nfo_locations_follow_the_kodi_layout(MediaItemKind kind, string file, string[] expected) =>
        Assert.Equal(expected, NfoLocator.Candidates(kind, file));
}
