using System.Net;
using MediaManager.Application.Users;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Arama sayfası (İB 9.1): üst çubuktaki form, Türkçe katlama ve kütüphane erişimi.</summary>
public sealed class SearchPageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Search_page_finds_folded_titles_only_in_accessible_libraries()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        Guid libraryId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, DateTime.UtcNow);
            db.MediaLibraries.Add(library);
            db.MediaItems.Add(new Movie(library.Id, "Işıklı Şehir", 2020, DateTime.UtcNow));
            await db.SaveChangesAsync(Ct);
            libraryId = library.Id;
        }

        var granted = await factory.CreateUserAsync("ayse", AppRoles.User, libraryIds: libraryId);
        var outsider = await factory.CreateUserAsync("mehmet", AppRoles.User);

        var home = await GetAsync(client, "/", granted);
        Assert.Contains("role=\"search\"", home, StringComparison.Ordinal);
        Assert.Contains("Işıklı Şehir", await GetAsync(client, "/search?q=ISIKLI%20sehir", granted), StringComparison.Ordinal);
        Assert.DoesNotContain("Işıklı Şehir", await GetAsync(client, "/search?q=isikli", outsider), StringComparison.Ordinal);
        Assert.Contains("Işıklı Şehir", await GetAsync(client, $"/search?q=isikli&kind=Movie&sort=Title", granted), StringComparison.Ordinal);
    }

    private static async Task<string> GetAsync(HttpClient client, string url, Guid userId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(MediaManagerWebFactory.UserHeader, userId.ToString());
        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Ct);
    }
}
