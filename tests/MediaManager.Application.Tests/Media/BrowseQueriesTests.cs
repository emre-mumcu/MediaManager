using MediaManager.Application.Media;
using MediaManager.Application.Security;
using MediaManager.Application.Users;
using MediaManager.Domain.Accounts;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using MediaManager.Testing;

namespace MediaManager.Application.Tests.Media;

/// <summary>Kişi ve koleksiyon sayfaları, tür/etiket filtresi (İB 6.5c); erişilemeyen içerikler görünmez (ADR-0015).</summary>
public sealed class BrowseQueriesTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Person_page_groups_credits_by_role_and_shows_episode_work_as_the_series()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        await using var context = database.CreateContext();

        var person = await Queries(context).GetPersonAsync(seed.Person, Ct);

        Assert.NotNull(person);
        Assert.Equal("Çağan Irmak", person.Name);
        var actor = person.Groups.Single(g => g.Role == PersonRole.Actor);
        Assert.Equal([("Dizi", "Konuk"), ("Yetişkin Film", "Baba"), ("Aile Filmi", "Oğul")], actor.Items.Select(i => (i.Card.Title, i.Character!)));
        Assert.Equal(["Aile Filmi"], person.Groups.Single(g => g.Role == PersonRole.Director).Items.Select(i => i.Card.Title));
    }

    [Fact]
    public async Task Inaccessible_items_are_hidden_and_people_or_collections_without_visible_items_are_not_found()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var child = await database.CreateUserAsync();
        await using (var grant = database.CreateContext())
        {
            grant.UserLibraryAccess.Add(new UserLibraryAccess(child, seed.Library, Now));
            await grant.SaveChangesAsync(Ct);
        }

        await using var context = database.CreateContext();
        var queries = new MediaQueries(context, TestAccess.For(context, child, new AccessProfile([AppRoles.Child], 13, false)));

        Assert.Equal(["Aile Filmi", "Dizi"], (await queries.GetPersonAsync(seed.Person, Ct))!.Groups.SelectMany(g => g.Items).Select(i => i.Card.Title).Distinct().Order(StringComparer.Ordinal));
        Assert.Null(await queries.GetPersonAsync(seed.AdultOnlyPerson, Ct));
        Assert.Null(await queries.GetCollectionAsync(seed.AdultCollection, Ct));
        Assert.Equal(["Aile Serisi"], (await queries.GetCollectionsAsync(Ct)).Select(c => c.Name));
    }

    [Fact]
    public async Task Collections_list_and_page_follow_the_collection_order()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        await using var context = database.CreateContext();
        var queries = Queries(context);

        var list = await queries.GetCollectionsAsync(Ct);
        Assert.Equal([("Aile Serisi", 2), ("Yetişkin Serisi", 1)], list.Select(c => (c.Name, c.ItemCount)));
        Assert.Equal("Aile Filmi", list[0].Cover!.Title);
        Assert.Equal(["Aile Filmi", "Dizi"], (await queries.GetCollectionAsync(seed.FamilyCollection, Ct))!.Items.Select(i => i.Title));
    }

    [Fact]
    public async Task Library_can_be_filtered_by_genre_and_tag_ignoring_turkish_case()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        await using var context = database.CreateContext();
        var queries = Queries(context);

        var filters = await queries.GetLibraryFiltersAsync(seed.Library, Ct);
        Assert.Equal(["Bilim Kurgu", "Dram"], filters.Genres);
        Assert.Equal(["Klasik"], filters.Tags);
        Assert.Equal(["Aile Filmi", "Yetişkin Film"], (await queries.GetLibraryItemsAsync(seed.Library, "DRAM", null, Ct)).Select(c => c.Title).Order(StringComparer.Ordinal));
        Assert.Equal(["Aile Filmi"], (await queries.GetLibraryItemsAsync(seed.Library, "BİLİM KURGU", "klasik", Ct)).Select(c => c.Title));
        Assert.Empty(await queries.GetLibraryItemsAsync(seed.Library, "Western", null, Ct));
    }

    private static MediaQueries Queries(Infrastructure.Persistence.MediaDbContext context) => new(context, TestAccess.Administrator(context));

    /// <summary>
    /// Tek kütüphane: "Aile Filmi" (7+, 2005; Dram + Bilim Kurgu, Klasik; kişi oyuncu "Oğul" ve yönetmen), "Yetişkin Film" (18+, 2010;
    /// Dram; kişi oyuncu "Baba"; yalnızca yetişkin filminde oynayan ikinci kişi), "Dizi" (7+, 2015; bölümünde kişi konuk).
    /// Koleksiyonlar: "Aile Serisi" (Aile Filmi, Dizi), "Yetişkin Serisi" (Yetişkin Film).
    /// </summary>
    private static async Task<Seed> SeedAsync(TestDatabase database)
    {
        await using var context = database.CreateContext();
        var seven = context.ContentRatings.Single(r => r.Code == "7+").Id;
        var adultRating = context.ContentRatings.Single(r => r.Code == "18+").Id;
        var library = MediaLibrary.Create("Karışık", LibraryKind.Movies, Now);
        var folder = library.AddFolder(@"D:\Karışık", Now);
        var person = new Person("Çağan Irmak");
        var adultOnly = new Person("Yalnız Yetişkin");
        var drama = new Genre("Dram");
        var scifi = new Genre("Bilim Kurgu");
        var classic = new Tag("Klasik");

        var family = new Movie(library.Id, "Aile Filmi", 2005, Now);
        family.AddFile(folder.Id, "aile.mkv", 1, Now);
        family.SetContentRating(seven, Now);
        family.SetGenres([drama, scifi], Now);
        family.SetTags([classic], Now);
        family.SetPeople([(person, PersonRole.Actor, "Oğul"), (person, PersonRole.Director, null)], Now);

        var adult = new Movie(library.Id, "Yetişkin Film", 2010, Now);
        adult.AddFile(folder.Id, "yetiskin.mkv", 1, Now);
        adult.SetContentRating(adultRating, Now);
        adult.SetGenres([drama], Now);
        adult.SetPeople([(person, PersonRole.Actor, "Baba"), (adultOnly, PersonRole.Actor, null)], Now);

        var series = new Series(library.Id, "Dizi", 2015, Now);
        series.SetContentRating(seven, Now);
        var season = new Season(library.Id, series.Id, 1, Now);
        var episode = new Episode(library.Id, series.Id, season.Id, 1, null, null, null, Now);
        episode.AddFile(folder.Id, @"Dizi\S01E01.mkv", 1, Now);
        episode.SetPeople([(person, PersonRole.Actor, "Konuk")], Now);

        var familyCollection = new Collection("Aile Serisi", Now);
        var adultCollection = new Collection("Yetişkin Serisi", Now);
        context.MediaLibraries.Add(library);
        context.AddRange(person, adultOnly, drama, scifi, classic, familyCollection, adultCollection);
        context.MediaItems.AddRange(family, adult, series, season, episode);
        context.CollectionItems.AddRange(
            new CollectionItem(familyCollection.Id, family.Id, 2005),
            new CollectionItem(familyCollection.Id, series.Id, 2015),
            new CollectionItem(adultCollection.Id, adult.Id, 2010));
        await context.SaveChangesAsync(Ct);
        return new Seed(library.Id, person.Id, adultOnly.Id, familyCollection.Id, adultCollection.Id);
    }

    private sealed record Seed(Guid Library, Guid Person, Guid AdultOnlyPerson, Guid FamilyCollection, Guid AdultCollection);
}
