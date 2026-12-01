using System.Net;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>/api/progress güvenliği ve uçtan uca "Devam Et" akışı (İB 3.5).</summary>
public sealed class ProgressApiTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Request_without_client_header_is_forbidden()
    {
        // Risks.md S10: başka bir sitenin formu özel başlık ekleyemez.
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var (_, fileId) = await SeedAsync(factory);

        var response = await client.PostAsJsonAsync("/api/progress", new { fileId, positionSeconds = 1800 }, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1e12)]
    public async Task Implausible_positions_are_rejected(double seconds)
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var (_, fileId) = await SeedAsync(factory);

        var response = await PostAsync(client, fileId, seconds);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_file_is_404()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(client, Guid.CreateVersion7(), 10)).StatusCode);
    }

    [Fact]
    public async Task Progress_appears_in_continue_watching_and_resume_position_until_completed()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var (itemId, fileId) = await SeedAsync(factory);

        // %2: Devam Et'e eklenmez.
        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync(client, fileId, 120)).StatusCode);
        Assert.DoesNotContain("Devam Et", await client.GetStringAsync("/", Ct), StringComparison.Ordinal);

        // %30: Devam Et'te görünür; oynatıcı sayfası kaldığı yerden başlar.
        await PostAsync(client, fileId, 1800);
        var home = await client.GetStringAsync("/", Ct);
        Assert.Contains("Devam Et", home, StringComparison.Ordinal);
        Assert.Contains($"href=\"items/{itemId}\"", home, StringComparison.Ordinal);
        Assert.Contains("mm-fill-30 ", home, StringComparison.Ordinal);
        var item = await client.GetStringAsync($"/items/{itemId}", Ct);
        Assert.Contains("data-mm-resume=\"1800\"", await client.GetStringAsync($"/play/{itemId}", Ct), StringComparison.Ordinal);
        Assert.Contains("Kaldığın yer: 30:00", item, StringComparison.Ordinal);

        // %92: izlendi; Devam Et'ten çıkar, kaldığı yer sıfırlanır.
        await PostAsync(client, fileId, 5520);
        Assert.DoesNotContain("Devam Et", await client.GetStringAsync("/", Ct), StringComparison.Ordinal);
        var played = await client.GetStringAsync($"/items/{itemId}", Ct);
        Assert.Contains("İzlendi", played, StringComparison.Ordinal);
        Assert.Contains("data-mm-resume=\"0\"", await client.GetStringAsync($"/play/{itemId}", Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Progress_script_is_served_locally()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var home = await client.GetStringAsync("/", Ct);
        var scriptUrl = System.Text.RegularExpressions.Regex.Match(home, "src=\"(js/player-progress[^\"]*\\.js)\"").Groups[1].Value;
        var script = await client.GetStringAsync("/" + scriptUrl, Ct);

        Assert.Contains("X-MM-Request", script, StringComparison.Ordinal);
        Assert.Contains("keepalive", script, StringComparison.Ordinal);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid fileId, double seconds)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/progress")
        {
            Content = JsonContent.Create(new { fileId, positionSeconds = seconds }),
        };
        request.Headers.Add("X-MM-Request", "1");
        return client.SendAsync(request, Ct);
    }

    private static async Task<(Guid ItemId, Guid FileId)> SeedAsync(MediaManagerWebFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var now = DateTime.UtcNow;
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, now);
        var folder = library.AddFolder(@"D:\Filmler", now);
        folder.UpdateStatus(SourceStatus.Online, now);
        var movie = new Movie(library.Id, "Uzun Film", 2020, now);
        var file = movie.AddFile(folder.Id, "Uzun Film (2020).mkv", 1, now);
        file.RecordProbe("matroska,webm", TimeSpan.FromMinutes(100), null, [], now);
        db.MediaLibraries.Add(library);
        db.MediaItems.Add(movie);
        await db.SaveChangesAsync(Ct);
        return (movie.Id, file.Id);
    }
}
