using System.Net;
using System.Net.Http.Headers;
using MediaManager.Application.Jobs;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Ana sayfa, kütüphane ve içerik sayfaları (İB 4.6) ile Direct Play akışı (İB 3.4).</summary>
public sealed class MediaPagesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Home_without_libraries_invites_to_add_one()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/", Ct);

        Assert.Contains("Henüz kütüphane yok", html, StringComparison.Ordinal);
        Assert.Contains("href=\"libraries\">Kütüphane ekle</a>", html, StringComparison.Ordinal);
        Assert.Contains("<h1 class=\"visually-hidden\">Ana sayfa</h1>", html, StringComparison.Ordinal);
        Assert.Contains("css/app", html, StringComparison.Ordinal);
        Assert.DoesNotContain("src=\"http", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=\"http", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Large_library_is_paged_with_plain_links()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        Guid libraryId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            libraryId = (await ScaleSeed.SeedAsync(db, new ScaleSeedOptions { Movies = 70, Series = 0, People = 5 }, Ct)).MoviesLibraryId;
        }

        var first = await client.GetStringAsync($"/libraries/{libraryId}", Ct);
        var second = await client.GetStringAsync($"/libraries/{libraryId}?page=2", Ct);

        Assert.Equal(60, CountTiles(first));
        Assert.Contains($"href=\"libraries/{libraryId}?page=2\" rel=\"next\"", first, StringComparison.Ordinal);
        Assert.Equal(10, CountTiles(second));
        Assert.Contains("<li class=\"page-item active\" aria-current=\"page\"><span class=\"page-link\">2</span>", second, StringComparison.Ordinal);
        Assert.Equal(10, CountTiles(await client.GetStringAsync($"/libraries/{libraryId}?page=99", Ct)));

        static int CountTiles(string html) => html.Split("class=\"mm-art\"").Length - 1;
    }

    [Fact]
    public async Task Libraries_page_has_the_create_form()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/libraries", Ct);

        Assert.Contains("<h1 class=\"h2 mb-0 me-auto\">Kütüphaneler</h1>", html, StringComparison.Ordinal);
        Assert.Contains("href=\"libraries/unmatched\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"_handler\" value=\"create-library\"", html, StringComparison.Ordinal);
        Assert.Contains("<option value=\"Videos\">Videolar</option>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Submitting_the_form_creates_library_and_redirects_to_it()
    {
        using var media = new TemporaryDirectory("mm-ui-");
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var response = await HtmlForms.SubmitAsync(client, "/libraries", "create-library", new Dictionary<string, string>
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

        var response = await HtmlForms.SubmitAsync(client, "/libraries", "create-library", new Dictionary<string, string>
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

        var response = await client.PostAsync("/libraries", content, Ct);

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
        Assert.Contains($"href=\"play/{itemId}\"", page, StringComparison.Ordinal);
        var player = await client.GetStringAsync($"/play/{itemId}", Ct);
        Assert.Contains($"src=\"api/stream/{fileId}\"", player, StringComparison.Ordinal);
        Assert.Contains("data-mm-player", player, StringComparison.Ordinal);
        Assert.DoesNotContain(media.Path, page + player, StringComparison.OrdinalIgnoreCase); // mutlak yol istemciye gitmez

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

    [Fact]
    public async Task Home_shows_a_recently_added_shelf_per_library()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var (itemId, _) = await SeedAsync(factory, @"D:\Filmler", "Tatil.mp4", 1, SourceStatus.Online);

        var html = await client.GetStringAsync("/", Ct);

        Assert.Contains("<h2 id=\"shelf-", html, StringComparison.Ordinal);
        Assert.Contains(">Filmler</h2>", html, StringComparison.Ordinal);
        Assert.Contains("Tümünü gör", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"items/{itemId}\"", html, StringComparison.Ordinal);
        Assert.Contains("mm-shelf posters", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Library_page_renders_job_messages_in_the_selected_language()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var (itemId, _) = await SeedAsync(factory, @"D:\Filmler", "Tatil.mp4", 1, SourceStatus.Online);
        var libraryId = await AddJobsAsync(factory, itemId);

        var turkish = await client.GetStringAsync($"/libraries/{libraryId}", Ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/libraries/{libraryId}");
        request.Headers.Add("Cookie", ".AspNetCore.Culture=c%3Den-US%7Cuic%3Den-US");
        var english = await (await client.SendAsync(request, Ct)).Content.ReadAsStringAsync(Ct);

        Assert.Contains("12 dosya tarandı, 3 yeni", turkish, StringComparison.Ordinal);
        Assert.Contains("Çevrimiçi", turkish, StringComparison.Ordinal);
        Assert.Contains("12 files scanned, 3 new", english, StringComparison.Ordinal);
        Assert.Contains("Scan now", english, StringComparison.Ordinal);
        Assert.Contains("Online", english, StringComparison.Ordinal);
        Assert.Contains("Completed", english, StringComparison.Ordinal);

        // Eski sürümün serbest metni gösterilmez; işin teknik hata özeti gösterilir (ADR-0031).
        Assert.DoesNotContain("eski serbest metin", turkish, StringComparison.Ordinal);
        Assert.Contains("ffprobe çıkış kodu 1", english, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Item_page_is_localized_and_shows_relative_path_only()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var (itemId, _) = await SeedAsync(factory, @"D:\Filmler", @"Tatil\Tatil.mp4", 1, SourceStatus.Online);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/items/{itemId}");
        request.Headers.Add("Cookie", ".AspNetCore.Culture=c%3Dde-DE%7Cuic%3Dde-DE");

        var html = await (await client.SendAsync(request, Ct)).Content.ReadAsStringAsync(Ct);

        Assert.Contains("Technische Details", html, StringComparison.Ordinal);
        Assert.Contains("Analyse ausstehend", html, StringComparison.Ordinal);
        Assert.Contains("mm-detail-hero", html, StringComparison.Ordinal);
        Assert.Contains("<h1 id=\"item-title\"", html, StringComparison.Ordinal);
        Assert.Contains(@"Tatil\Tatil.mp4", html, StringComparison.Ordinal);
        Assert.DoesNotContain(@"D:\Filmler", html, StringComparison.Ordinal);
    }

    /// <summary>İB 6.3: sürüm seçimi, harici altyazılar ve ekstralar; ekstralar kütüphane listesinde görünmez.</summary>
    [Fact]
    public async Task Item_page_offers_versions_subtitles_and_extras()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var (itemId, mainFile) = await SeedAsync(factory, @"D:\Filmler", @"Film (2010)\Film (2010).mkv", 1, SourceStatus.Online, title: "Film");
        Guid fourK, trailerId, libraryId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            var now = DateTime.UtcNow;
            var movie = await db.MediaItems.Include(i => i.Files).SingleAsync(i => i.Id == itemId, Ct);
            libraryId = movie.LibraryId;
            var folderId = movie.Files.Single().LibraryFolderId;
            var file = movie.AddFile(folderId, @"Film (2010)\Film (2010) - 4K.mkv", 1, now);
            file.SetVersion("4K", null);
            fourK = file.Id;
            db.ExternalSubtitles.Add(new ExternalSubtitle(mainFile, @"Film (2010)\Film (2010).tr.forced.srt", "srt", "tur", true, false, false, 1, now));
            var trailer = new Video(movie.LibraryId, "Resmî Fragman", now);
            trailer.MarkAsExtra(itemId, ExtraType.Trailer, now);
            trailer.AddFile(folderId, @"Film (2010)\Trailers\Resmî Fragman.mkv", 1, now);
            db.MediaItems.Add(trailer);
            trailerId = trailer.Id;
            await db.SaveChangesAsync(Ct);
        }

        var page = await client.GetStringAsync($"/items/{itemId}", Ct);
        Assert.Contains($"href=\"play/{itemId}?file={mainFile}\"", page, StringComparison.Ordinal);
        Assert.Contains($"href=\"items/{itemId}?file={fourK}\"", page, StringComparison.Ordinal);
        Assert.Contains(">Ana sürüm</a>", page, StringComparison.Ordinal);
        Assert.Contains("Harici altyazılar", page, StringComparison.Ordinal);
        Assert.Contains("tur · srt · zorunlu", page, StringComparison.Ordinal);
        Assert.Contains("Ekstralar", page, StringComparison.Ordinal);
        Assert.Contains($"href=\"items/{trailerId}\"", page, StringComparison.Ordinal);

        var chosen = await client.GetStringAsync($"/items/{itemId}?file={fourK}", Ct);
        Assert.Contains($"href=\"play/{itemId}?file={fourK}\"", chosen, StringComparison.Ordinal);
        Assert.Contains($"src=\"api/stream/{fourK}\"", await client.GetStringAsync($"/play/{itemId}?file={fourK}", Ct), StringComparison.Ordinal);

        var extraPage = await client.GetStringAsync($"/items/{trailerId}", Ct);
        Assert.Contains($"href=\"items/{itemId}\"", extraPage, StringComparison.Ordinal);
        Assert.Contains("Fragman", extraPage, StringComparison.Ordinal);

        Assert.DoesNotContain("Resmî Fragman", await client.GetStringAsync($"/libraries/{libraryId}", Ct), StringComparison.Ordinal);
    }

    /// <summary>Phase 4 kabul kriteri (S5): render edilen hiçbir sayfa dış adrese başvurmaz.</summary>
    [Fact]
    public async Task Rendered_pages_reference_no_external_resources()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var (itemId, _) = await SeedAsync(factory, @"D:\Filmler", "Tatil.mp4", 1, SourceStatus.Online);
        var libraryId = await AddJobsAsync(factory, itemId);

        foreach (var url in new[] { "/", "/libraries", $"/libraries/{libraryId}", $"/items/{itemId}", "/not-found", "/error" })
        {
            var html = await client.GetStringAsync(url, Ct);

            Assert.DoesNotMatch("(src|href|action|poster)\\s*=\\s*\"(https?:)?//", html);
            Assert.DoesNotMatch("url\\(\\s*['\"]?(https?:)?//", html);
        }
    }

    /// <summary>Phase 4 kabul kriteri (S9): betik içeren başlık ve dosya adları metin olarak görünür.</summary>
    [Fact]
    public async Task Script_in_titles_and_file_names_is_rendered_as_text()
    {
        const string payload = "<script>alert('x')</script>";
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var (itemId, _) = await SeedAsync(factory, @"D:\Filmler", $"{payload}.mp4", 1, SourceStatus.Online, title: payload);
        var libraryId = await LibraryOfAsync(factory, itemId);

        foreach (var url in new[] { "/", $"/libraries/{libraryId}", $"/items/{itemId}" })
        {
            var html = await client.GetStringAsync(url, Ct);

            Assert.DoesNotContain(payload, html, StringComparison.Ordinal);
            Assert.Contains("&lt;script&gt;", html, StringComparison.Ordinal);
        }
    }

    private static async Task<Guid> LibraryOfAsync(MediaManagerWebFactory factory, Guid itemId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        return (await db.MediaItems.SingleAsync(i => i.Id == itemId, Ct)).LibraryId;
    }

    private static async Task<Guid> AddJobsAsync(MediaManagerWebFactory factory, Guid itemId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var libraryId = (await db.MediaItems.SingleAsync(i => i.Id == itemId, Ct)).LibraryId;
        var now = DateTime.UtcNow;

        var scan = BackgroundJob.Create(JobKind.LibraryScan, JobPriority.Normal, now, libraryId);
        scan.Start(now);
        scan.ReportProgress(1, JobMessage.Of(JobMessageKind.ScanProgress, 12, 3).Format());
        scan.Succeed(now);
        var legacy = BackgroundJob.Create(JobKind.ArtworkBatch, JobPriority.Normal, now.AddSeconds(1), libraryId);
        legacy.Start(now);
        legacy.ReportProgress(1, "eski serbest metin");
        legacy.Succeed(now);
        var failed = BackgroundJob.Create(JobKind.ProbeBatch, JobPriority.Normal, now.AddSeconds(2), libraryId, maxAttempts: 1);
        failed.Start(now);
        failed.Fail("ffprobe çıkış kodu 1", now);
        db.BackgroundJobs.AddRange(scan, legacy, failed);
        await db.SaveChangesAsync(Ct);
        return libraryId;
    }

    private static async Task<(Guid ItemId, Guid FileId)> SeedAsync(
        MediaManagerWebFactory factory, string folderPath, string fileName, long size, SourceStatus status, string title = "Tatil")
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var now = DateTime.UtcNow;
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, now);
        var folder = library.AddFolder(folderPath, now);
        folder.UpdateStatus(status, now);
        var movie = new Movie(library.Id, title, 2024, now);
        var file = movie.AddFile(folder.Id, fileName, size, now);
        db.MediaLibraries.Add(library);
        db.MediaItems.Add(movie);
        await db.SaveChangesAsync(Ct);
        return (movie.Id, file.Id);
    }
}
