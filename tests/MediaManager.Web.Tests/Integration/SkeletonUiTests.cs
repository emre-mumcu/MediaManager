using System.Net;
using System.Net.Http.Headers;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Phase 3 iskelet arayüzü ve Direct Play akışı (İB 3.4).</summary>
public sealed class SkeletonUiTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Home_page_renders_with_local_bootstrap_and_create_form()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/", Ct);

        Assert.Contains("<h1 class=\"h3 mb-4\">Kütüphaneler</h1>", html, StringComparison.Ordinal);
        Assert.Contains("css/app", html, StringComparison.Ordinal);
        Assert.Contains("lib/bootstrap-icons-1.13.2/bootstrap-icons", html, StringComparison.Ordinal);
        Assert.Contains("name=\"_handler\" value=\"create-library\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("src=\"http", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=\"http", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Submitting_the_form_creates_library_and_redirects_to_it()
    {
        using var media = new TemporaryDirectory("mm-ui-");
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var response = await HtmlForms.SubmitAsync(client, "/", "create-library", new Dictionary<string, string>
        {
            ["Form.Name"] = "Aile Videoları",
            ["Form.Kind"] = nameof(LibraryKind.Videos),
            ["Form.FolderPath"] = media.Path,
        }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Matches("/libraries/[0-9a-f-]{36}$", response.RequestMessage!.RequestUri!.AbsolutePath);
        var html = await response.Content.ReadAsStringAsync(Ct);
        Assert.Contains("Aile Videoları", html, StringComparison.Ordinal);
        Assert.Contains("Çevrimiçi", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Invalid_form_shows_error_and_creates_nothing()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var response = await HtmlForms.SubmitAsync(client, "/", "create-library", new Dictionary<string, string>
        {
            ["Form.Name"] = "Göreli",
            ["Form.Kind"] = nameof(LibraryKind.Movies),
            ["Form.FolderPath"] = "Filmler",
        }, Ct);

        var html = await response.Content.ReadAsStringAsync(Ct);
        Assert.Contains("alert-danger", html, StringComparison.Ordinal);
        Assert.Contains("mutlak", html, StringComparison.Ordinal);
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<MediaDbContext>().MediaLibraries.CountAsync(Ct));
    }

    [Fact]
    public async Task Request_without_antiforgery_token_is_rejected()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["_handler"] = "create-library",
            ["Form.Name"] = "Saldırı",
            ["Form.FolderPath"] = @"C:\",
        });

        var response = await client.PostAsync("/", content, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Item_page_has_player_and_stream_supports_ranges()
    {
        using var media = new TemporaryDirectory("mm-ui-");
        var bytes = Enumerable.Range(0, 10_000).Select(i => (byte)(i % 251)).ToArray();
        await File.WriteAllBytesAsync(media.Combine("Tatil (2024).mp4"), bytes, Ct);
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var (itemId, fileId) = await SeedAsync(factory, media.Path, "Tatil (2024).mp4", bytes.Length, SourceStatus.Online);

        var page = await client.GetStringAsync($"/items/{itemId}", Ct);
        Assert.Contains($"src=\"api/stream/{fileId}\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain(media.Path, page, StringComparison.OrdinalIgnoreCase); // mutlak yol istemciye gitmez

        var full = await client.GetAsync($"/api/stream/{fileId}", Ct);
        Assert.Equal(HttpStatusCode.OK, full.StatusCode);
        Assert.Equal("video/mp4", full.Content.Headers.ContentType?.MediaType);
        Assert.Equal("bytes", full.Headers.AcceptRanges.Single());
        Assert.Equal(bytes, await full.Content.ReadAsByteArrayAsync(Ct));

        using var rangeRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/stream/{fileId}");
        rangeRequest.Headers.Range = new RangeHeaderValue(1000, 1099);
        var partial = await client.SendAsync(rangeRequest, Ct);
        Assert.Equal(HttpStatusCode.PartialContent, partial.StatusCode);
        Assert.Equal("bytes 1000-1099/10000", partial.Content.Headers.ContentRange?.ToString());
        Assert.Equal(bytes[1000..1100], await partial.Content.ReadAsByteArrayAsync(Ct));
    }

    [Fact]
    public async Task Offline_source_and_unknown_ids_have_clear_statuses()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var (itemId, fileId) = await SeedAsync(factory, @"Q:\Takılı Olmayan Disk", "a.mp4", 1, SourceStatus.Offline);

        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync($"/api/stream/{fileId}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/stream/{Guid.CreateVersion7()}", Ct)).StatusCode);
        Assert.Contains("çevrimdışı", await client.GetStringAsync($"/items/{itemId}", Ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/items/{Guid.CreateVersion7()}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/libraries/{Guid.CreateVersion7()}", Ct)).StatusCode);
    }

    private static async Task<(Guid ItemId, Guid FileId)> SeedAsync(MediaManagerWebFactory factory, string folderPath, string fileName, long size, SourceStatus status)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var now = DateTime.UtcNow;
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, now);
        var folder = library.AddFolder(folderPath, now);
        folder.UpdateStatus(status, now);
        var movie = new Movie(library.Id, "Tatil", 2024, now);
        var file = movie.AddFile(folder.Id, fileName, size, now);
        db.MediaLibraries.Add(library);
        db.MediaItems.Add(movie);
        await db.SaveChangesAsync(Ct);
        return (movie.Id, file.Id);
    }
}
