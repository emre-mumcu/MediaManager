using System.Net;
using MediaManager.Application.Users;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Favori ve izleme listesi düğmeleri ve sayfaları (İB 9.2): içerik sayfasındaki form, liste sayfaları, geçmiş.</summary>
public sealed class UserListPageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Favorite_button_adds_the_item_to_the_favorites_page()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        Guid libraryId, movieId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, DateTime.UtcNow);
            var movie = new Movie(library.Id, "Çiçekli Bahçe", 2020, DateTime.UtcNow);
            db.MediaLibraries.Add(library);
            db.MediaItems.Add(movie);
            await db.SaveChangesAsync(Ct);
            (libraryId, movieId) = (library.Id, movie.Id);
        }

        var user = await factory.CreateUserAsync("ayse", AppRoles.User, libraryIds: libraryId);
        client.DefaultRequestHeaders.Add(MediaManagerWebFactory.UserHeader, user.ToString());

        Assert.DoesNotContain("Çiçekli Bahçe", await client.GetStringAsync("/favorites", Ct), StringComparison.Ordinal);
        using (var response = await HtmlForms.SubmitAsync(client, $"/items/{movieId}", $"user-list-{movieId:N}",
                   new Dictionary<string, string> { ["ListAction"] = "favorite-on" }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("aria-pressed=\"true\"", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        Assert.Contains("Çiçekli Bahçe", await client.GetStringAsync("/favorites", Ct), StringComparison.Ordinal);
        Assert.DoesNotContain("Çiçekli Bahçe", await client.GetStringAsync("/watchlist", Ct), StringComparison.Ordinal);
        Assert.Contains("bi-clock-history", await client.GetStringAsync("/history", Ct), StringComparison.Ordinal);
    }
}
