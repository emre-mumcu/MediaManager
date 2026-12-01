using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>İçerik sayfasında yerel metadata (İB 6.5a): açıklama, türler, bilgiler ve oyuncular; ülke ve dil adları sayfanın dilinde.</summary>
public sealed class MetadataPagesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Item_page_shows_overview_genres_details_and_cast_in_the_page_language()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        Guid itemId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            var now = DateTime.UtcNow;
            var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, now);
            var folder = library.AddFolder(@"D:\Filmler", now);
            folder.UpdateStatus(SourceStatus.Online, now);
            var movie = new Movie(library.Id, "Babam ve Oğlum", 2005, now);
            movie.AddFile(folder.Id, "Babam ve Oğlum (2005).mkv", 1, now);
            var genre = new Genre("Dram");
            var director = new Person("Çağan Irmak");
            var actor = new Person("Fikret Kuşkan");
            var collection = new Collection("Çağan Irmak Filmleri", now);
            movie.SetOverview("Bir baba ile oğlunun hikâyesi.", now);
            movie.SetOriginalTitle("Babam ve Oğlum (Orijinal)", now);
            movie.SetGenres([genre], now);
            movie.SetPeople([(actor, PersonRole.Actor, "Sadık"), (director, PersonRole.Director, null)], now);
            movie.SetCountries(["TR"], now);
            movie.SetOriginalLanguage("tur", now);
            movie.SetPersonalRating(9, now);
            db.MediaLibraries.Add(library);
            db.AddRange(genre, director, actor, collection);
            db.MediaItems.Add(movie);
            db.CollectionItems.Add(new CollectionItem(collection.Id, movie.Id, 2005));
            await db.SaveChangesAsync(Ct);
            itemId = movie.Id;
        }

        var page = await client.GetStringAsync($"/items/{itemId}", Ct);
        Assert.Contains("Bir baba ile oğlunun hikâyesi.", page, StringComparison.Ordinal);
        Assert.Contains("?genre=Dram\">Dram</a>", page, StringComparison.Ordinal);
        Assert.Contains("Babam ve Oğlum (Orijinal)", page, StringComparison.Ordinal);
        Assert.Contains("Çağan Irmak", page, StringComparison.Ordinal);
        Assert.Contains("Sadık", page, StringComparison.Ordinal);
        Assert.Contains("9/10", page, StringComparison.Ordinal);
        Assert.Contains("Çağan Irmak Filmleri", page, StringComparison.Ordinal);
        Assert.Contains("Türkiye", page, StringComparison.Ordinal);
        Assert.Contains("Türkçe", page, StringComparison.Ordinal);

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/items/{itemId}");
        request.Headers.Add("Cookie", ".AspNetCore.Culture=c%3Den-US%7Cuic%3Den-US");
        var english = await (await client.SendAsync(request, Ct)).Content.ReadAsStringAsync(Ct);
        Assert.Contains("Cast", english, StringComparison.Ordinal);
        Assert.Contains("Turkish", english, StringComparison.Ordinal);
    }
}
