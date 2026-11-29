using System.Net;
using System.Net.Http.Headers;
using MediaManager.Application.Abstractions;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>/api/img: içerik türü, ETag/304, sürümlü önbellek ve yol güvenliği.</summary>
public sealed class ImageEndpointTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Existing_poster_is_served_as_webp_with_etag_and_revalidation()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var itemId = await SeedAsync(factory, @"artwork\aa\poster.webp", "WEBPDATA"u8.ToArray());

        var response = await client.GetAsync($"/api/img/{itemId}/poster", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/webp", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("\"1\"", response.Headers.ETag?.Tag);
        AssertRevalidates(response);
        Assert.Equal("WEBPDATA", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Current_version_in_url_is_cached_as_immutable()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var itemId = await SeedAsync(factory, @"artwork\aa\poster.webp", [1, 2, 3]);

        var current = await client.GetAsync($"/api/img/{itemId}/POSTER?v=1", Ct);
        var stale = await client.GetAsync($"/api/img/{itemId}/poster?v=0", Ct);

        var cacheControl = current.Headers.CacheControl!;
        Assert.True(cacheControl.Private);
        Assert.Equal(TimeSpan.FromDays(365), cacheControl.MaxAge);
        Assert.Contains(cacheControl.Extensions, extension => extension.Name == "immutable");
        AssertRevalidates(stale);
    }

    private static void AssertRevalidates(HttpResponseMessage response)
    {
        var cacheControl = response.Headers.CacheControl!;
        Assert.True(cacheControl.Private);
        Assert.True(cacheControl.NoCache);
        Assert.Null(cacheControl.MaxAge);
    }

    [Fact]
    public async Task Matching_etag_returns_304()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var itemId = await SeedAsync(factory, @"artwork\aa\poster.webp", [1, 2, 3]);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/img/{itemId}/poster");
        request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue("\"1\""));

        var response = await client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.NotModified, response.StatusCode);
    }

    [Theory]
    [InlineData("backdrop")]  // bu türde görsel yok
    [InlineData("logo")]      // bilinmeyen tür
    public async Task Missing_or_unknown_artwork_type_is_404(string type)
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var itemId = await SeedAsync(factory, @"artwork\aa\poster.webp", [1]);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/img/{itemId}/{type}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Unknown_item_and_missing_file_are_404()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var itemId = await SeedAsync(factory, @"artwork\aa\poster.webp", content: null);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/img/{Guid.CreateVersion7()}/poster", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/img/{itemId}/poster", Ct)).StatusCode);
    }

    [Fact]
    public async Task Cache_path_escaping_the_cache_directory_is_never_served()
    {
        // Alan kuralı '..' içeren yolu reddeder; veritabanı doğrudan değiştirilse bile uç nokta dosyayı sunmaz (S3).
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var itemId = await SeedAsync(factory, @"artwork\aa\poster.webp", [1]);
        await File.WriteAllTextAsync(Path.Combine(factory.DataRoot, "gizli.txt"), "gizli", Ct);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            await db.Database.ExecuteSqlAsync($"UPDATE Artwork SET CachePath = {@"..\gizli.txt"}", Ct);
        }

        var response = await client.GetAsync($"/api/img/{itemId}/poster", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task<Guid> SeedAsync(MediaManagerWebFactory factory, string cachePath, byte[]? content)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var paths = scope.ServiceProvider.GetRequiredService<AppPaths>();
        var now = DateTime.UtcNow;

        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, now);
        var movie = new Movie(library.Id, "Film", 2020, now);
        db.MediaLibraries.Add(library);
        db.MediaItems.Add(movie);
        db.Artworks.Add(Artwork.Create(movie.Id, ArtworkType.Poster, ArtworkSource.User, cachePath, 600, 900, now));
        await db.SaveChangesAsync(Ct);

        if (content is not null)
        {
            var fullPath = Path.Combine(paths.Cache, cachePath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            await File.WriteAllBytesAsync(fullPath, content, Ct);
        }

        return movie.Id;
    }
}
