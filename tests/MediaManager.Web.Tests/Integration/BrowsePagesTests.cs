using System.Net;
using MediaManager.Application.Users;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using static MediaManager.Web.Tests.Integration.UserManagementTests;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Kişi ve koleksiyon sayfaları, tür/etiket filtresi (İB 6.5c).</summary>
public sealed class BrowsePagesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Person_collection_and_filter_pages_render_with_links()
    {
        using var factory = new MediaManagerWebFactory();
        var seed = await SeedAsync(factory);
        using var admin = ClientFor(factory, null);

        var item = await admin.GetStringAsync($"/items/{seed.Movie}", Ct);
        Assert.Contains($"href=\"people/{seed.Person}\"", item, StringComparison.Ordinal);
        Assert.Contains($"href=\"collections/{seed.Collection}\"", item, StringComparison.Ordinal);
        Assert.Contains($"href=\"libraries/{seed.Library}?tag=Klasik\"", item, StringComparison.Ordinal);

        var person = await admin.GetStringAsync($"/people/{seed.Person}", Ct);
        Assert.Contains("<h1 class=\"h2 mb-4\">Çağan Irmak</h1>", person, StringComparison.Ordinal);
        Assert.Contains("Oyuncu", person, StringComparison.Ordinal);
        Assert.Contains("Yönetmen", person, StringComparison.Ordinal);
        Assert.Contains("Oğul", person, StringComparison.Ordinal);

        var collections = await admin.GetStringAsync("/collections", Ct);
        Assert.Contains($"href=\"collections/{seed.Collection}\"", collections, StringComparison.Ordinal);
        Assert.Contains("Aile Serisi", await admin.GetStringAsync($"/collections/{seed.Collection}", Ct), StringComparison.Ordinal);

        var filtered = await admin.GetStringAsync($"/libraries/{seed.Library}?genre=dram", Ct);
        Assert.Contains($"href=\"items/{seed.Movie}\"", filtered, StringComparison.Ordinal);
        Assert.DoesNotContain($"href=\"items/{seed.Other}\"", filtered, StringComparison.Ordinal);
        Assert.Contains("aria-current=\"page\">Dram</a>", filtered, StringComparison.Ordinal);
        Assert.Contains("Bu filtreye uyan içerik yok.", await admin.GetStringAsync($"/libraries/{seed.Library}?genre=Western", Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task People_and_collections_are_not_found_without_library_access()
    {
        using var factory = new MediaManagerWebFactory();
        var seed = await SeedAsync(factory);
        var outsider = await factory.CreateUserAsync("mehmet", AppRoles.User);
        using var client = ClientFor(factory, outsider);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/people/{seed.Person}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/collections/{seed.Collection}", Ct)).StatusCode);
        Assert.DoesNotContain("Aile Serisi", await client.GetStringAsync("/collections", Ct), StringComparison.Ordinal);
    }

    private static async Task<Seed> SeedAsync(MediaManagerWebFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var now = DateTime.UtcNow;
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, now);
        var folder = library.AddFolder(@"D:\Filmler", now);
        folder.UpdateStatus(SourceStatus.Online, now);
        var person = new Person("Çağan Irmak");
        var drama = new Genre("Dram");
        var classic = new Tag("Klasik");
        var collection = new Collection("Aile Serisi", now);
        var movie = new Movie(library.Id, "Babam ve Oğlum", 2005, now);
        movie.AddFile(folder.Id, "babam.mkv", 1, now);
        movie.SetGenres([drama], now);
        movie.SetTags([classic], now);
        movie.SetPeople([(person, PersonRole.Actor, "Oğul"), (person, PersonRole.Director, null)], now);
        var other = new Movie(library.Id, "Komedi Filmi", 2010, now);
        other.AddFile(folder.Id, "komedi.mkv", 1, now);
        db.MediaLibraries.Add(library);
        db.AddRange(person, drama, classic, collection);
        db.MediaItems.AddRange(movie, other);
        db.CollectionItems.Add(new CollectionItem(collection.Id, movie.Id, 2005));
        await db.SaveChangesAsync(Ct);
        return new Seed(library.Id, movie.Id, other.Id, person.Id, collection.Id);
    }

    private sealed record Seed(Guid Library, Guid Movie, Guid Other, Guid Person, Guid Collection);
}
