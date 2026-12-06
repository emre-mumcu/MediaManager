using MediaManager.Application.Media;
using MediaManager.Application.Search;
using MediaManager.Application.Security;
using MediaManager.Application.Users;
using MediaManager.Domain.Accounts;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Tests.Search;

/// <summary>Phase 9 kabul 1 ve 3: Türkçe/Almanca katlama ve erişim filtresi; gerçek SQLite FTS5 ile.</summary>
public sealed class SearchTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("ışık")]
    [InlineData("ISIK")]
    [InlineData("Işık")]
    [InlineData("isik")]
    [InlineData("IŞIK")]
    public void Turkish_variants_build_the_same_expression(string query) =>
        Assert.Equal("\"isik\"*", SearchExpression.Build(query));

    [Fact]
    public void Fts_syntax_cannot_be_injected_and_empty_queries_yield_nothing()
    {
        Assert.Equal("\"a\"* \"or\"* \"b\"* \"near\"* \"text\"* \"x\"*", SearchExpression.Build("a\" OR b* NEAR(text:x"));
        Assert.Null(SearchExpression.Build("  \"*:() "));
        Assert.Null(SearchExpression.Build(null));
        Assert.Equal(SearchExpression.MaxTerms, SearchExpression.Terms(string.Join(' ', Enumerable.Range(0, 20).Select(i => $"w{i}"))).Count);
    }

    [Theory]
    [InlineData("ışık", "Işık Ülkesi")]
    [InlineData("ISIK", "Işık Ülkesi")]
    [InlineData("isik ulke", "Işık Ülkesi")]
    [InlineData("Strasse", "Die Straße")]
    [InlineData("straße", "Die Straße")]
    [InlineData("Muller", "Müllers Reise")]
    [InlineData("müller", "Müllers Reise")]
    [InlineData("dram", "Işık Ülkesi")]
    [InlineData("kemal", "Işık Ülkesi")]
    [InlineData("1999", "Die Straße")]
    public async Task Folded_search_finds_titles_people_genres_and_years(string query, string expected)
    {
        using var database = await TestDatabase.CreateAsync();
        await SeedAsync(database);

        var results = await SearchAsync(database, query, db => TestAccess.Administrator(db));

        Assert.Contains(expected, results.Groups.SelectMany(g => g.Items).Select(i => i.Title));
    }

    [Fact]
    public async Task Index_follows_renames_and_people_are_found_by_name()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        await using (var context = database.CreateContext())
        {
            var movie = await context.MediaItems.SingleAsync(i => i.Id == seed.Light, Ct);
            movie.Rename("Gölge", null, Now);
            await context.SaveChangesAsync(Ct);
        }

        Assert.Empty((await SearchAsync(database, "ışık", db => TestAccess.Administrator(db))).Groups);
        Assert.Equal(["Gölge"], (await SearchAsync(database, "golge", db => TestAccess.Administrator(db))).Groups.Single().Items.Select(i => i.Title));
        Assert.Equal(["Kemal Sunal"], (await SearchAsync(database, "kemal", db => TestAccess.Administrator(db))).People.Select(p => p.Name));
    }

    [Fact]
    public async Task Results_follow_library_access_and_age_limits()
    {
        using var database = await TestDatabase.CreateAsync();
        var seed = await SeedAsync(database);
        var child = await database.CreateUserAsync();
        await using (var grant = database.CreateContext())
        {
            grant.UserLibraryAccess.Add(new UserLibraryAccess(child, seed.Library, Now));
            await grant.SaveChangesAsync(Ct);
        }

        var outsider = await database.CreateUserAsync();
        var childResults = await SearchAsync(database, "müller ışık straße", db => TestAccess.For(db, child, new AccessProfile([AppRoles.Child], 13, false)));
        Assert.Empty(childResults.Groups);
        var adult = await SearchAsync(database, "isik", db => TestAccess.For(db, child, new AccessProfile([AppRoles.Child], 13, false)));
        Assert.Empty(adult.Groups); // 18+
        var family = await SearchAsync(database, "muller", db => TestAccess.For(db, child, new AccessProfile([AppRoles.Child], 13, false)));
        Assert.Equal(["Müllers Reise"], family.Groups.SelectMany(g => g.Items).Select(i => i.Title));
        var none = await SearchAsync(database, "muller", db => TestAccess.For(db, outsider, new AccessProfile([AppRoles.User], null, false)));
        Assert.Empty(none.Groups);
        Assert.Empty(none.People);
    }

    private static async Task<SearchResults> SearchAsync(TestDatabase database, string query, Func<Infrastructure.Persistence.MediaDbContext, MediaAccess> access)
    {
        await using var context = database.CreateContext();
        var mediaAccess = access(context);
        var service = new SearchService(TestServices.SearchIndex(context), context, mediaAccess, new MediaQueries(context, mediaAccess));
        return await service.SearchAsync(query, null, SearchSort.Relevance, Ct);
    }

    private sealed record Seed(Guid Library, Guid Light);

    private static async Task<Seed> SeedAsync(TestDatabase database)
    {
        await using var context = database.CreateContext();
        var seven = context.ContentRatings.Single(r => r.Code == "7+").Id;
        var adult = context.ContentRatings.Single(r => r.Code == "18+").Id;
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, Now);
        var light = new Movie(library.Id, "Işık Ülkesi", 2001, Now);
        light.SetContentRating(adult, Now);
        light.SetGenres([new Genre("Dram")], Now);
        var person = new Person("Kemal Sunal");
        light.SetPeople([(person, PersonRole.Actor, null)], Now);
        var street = new Movie(library.Id, "Die Straße", 1999, Now);
        street.SetContentRating(adult, Now);
        var muller = new Movie(library.Id, "Müllers Reise", 2010, Now);
        muller.SetContentRating(seven, Now);
        context.MediaLibraries.Add(library);
        context.People.Add(person);
        context.MediaItems.AddRange(light, street, muller);
        await context.SaveChangesAsync(Ct);
        return new Seed(library.Id, light.Id);
    }
}
