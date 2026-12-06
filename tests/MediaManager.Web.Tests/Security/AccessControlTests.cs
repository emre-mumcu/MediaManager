using System.Net;
using System.Text.RegularExpressions;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Users;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticAssets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Security;

/// <summary>
/// Yetkilendirme ve erişim kontrolü bütün uçlarda (İB 5.4; ADR-0015; Risks.md S1–S2; Phase 5 kabul kriterleri 3–5):
/// uç taraması, oturumsuz istekler, kütüphane erişimi olmayan kullanıcı ve yaş sınırlı çocuk hesabı.
/// </summary>
public sealed partial class AccessControlTests
{
    /// <summary>Oturum gerektirmeyen uçların tamamı. Yeni bir açık uç eklenirse bu liste bilinçli olarak güncellenmelidir.</summary>
    private static readonly string[] AnonymousRoutes =
    [
        "/account/login",
        "/account/login/2fa",
        "/account/register",
        "/certificate",
        "/setup",
        "/error",
        "/error/404",
        "/error/{StatusCode:int}",
        "/not-found",
        "/culture",
        "/theme",
    ];

    /// <summary>
    /// Kimlikle içerik açan rotalar; hepsi aşağıdaki erişim testlerinde "erişimi olmayan kullanıcı" ve "yaş sınırlı çocuk"
    /// senaryolarıyla çağrılır. Yeni bir kimlikli rota eklenirse bu listeye ve testlere eklenmelidir.
    /// </summary>
    private static readonly string[] ContentRoutes =
    [
        "/collections/{Id:guid}",
        "/items/{Id:guid}",
        "/items/{Id:guid}/artwork",
        "/items/{Id:guid}/edit",
        "/libraries/{Id:guid}",
        "/people/{Id:guid}",
        "/photos/{Id:guid}",
        "/photos/{Id:guid}/albums",
        "/play/{Id:guid}",
        "/series/{Id:guid}",
        "/api/img/{itemId:guid}/preview",
        "/api/photos/{itemId:guid}/info",
        "/api/photos/{itemId:guid}/view",
        "/api/playback/{itemId:guid}/start",
        "/api/hls/{sessionId:guid}/{file}",
        "/api/hls/{sessionId:guid}/ping",
        "/api/hls/{sessionId:guid}/stop",
        "/api/segments/{fileId:guid}/{type}",
        "/api/segments/{fileId:guid}/{type}/clear",
        "/api/img/{itemId:guid}/{type}",
        "/api/stream/{fileId:guid}",
        "/api/subs/{fileId:guid}/embedded/{streamIndex:int:min(0)}",
        "/api/subs/{fileId:guid}/external/{subtitleId:guid}",
    ];

    /// <summary>
    /// Kimlikle hesap açan yönetim rotaları; <c>UserManagementTests</c> bunları yetkisiz kullanıcı ve kapsam dışı FamilyAdmin
    /// senaryolarıyla çağırır.
    /// </summary>
    internal static readonly string[] ManagementRoutes =
    [
        "/admin/users/{Id:guid}",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Only_the_known_public_routes_allow_anonymous_access()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var anonymous = RouteEndpoints(factory)
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(endpoint => endpoint.RoutePattern.RawText!)
            .Distinct()
            .Order(StringComparer.Ordinal);

        Assert.Equal(AnonymousRoutes.Order(StringComparer.Ordinal), anonymous);
    }

    [Fact]
    public void Every_route_with_an_id_is_covered_by_the_access_tests()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var idRoutes = RouteEndpoints(factory)
            .Select(endpoint => endpoint.RoutePattern.RawText!)
            .Where(pattern => pattern.Contains(":guid}", StringComparison.Ordinal))
            .Distinct()
            .Order(StringComparer.Ordinal);

        Assert.Equal(ContentRoutes.Concat(ManagementRoutes).Order(StringComparer.Ordinal), idRoutes);
    }

    [Fact]
    public async Task Every_protected_route_rejects_anonymous_requests()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var protectedEndpoints = RouteEndpoints(factory)
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .ToList();
        Assert.NotEmpty(protectedEndpoints);

        foreach (var endpoint in protectedEndpoints)
        {
            var methods = endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? ["GET"];
            foreach (var method in methods.Where(m => m is "GET" or "POST"))
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), SampleUrl(endpoint.RoutePattern.RawText!));
                request.Headers.Add(MediaManagerWebFactory.AnonymousHeader, "1");
                using var response = await client.SendAsync(request, Ct);

                var rejected = response.StatusCode == HttpStatusCode.Unauthorized
                    || (response.StatusCode == HttpStatusCode.Redirect
                        && response.Headers.Location!.OriginalString.Contains("/account/login", StringComparison.Ordinal));
                Assert.True(rejected, $"{method} {endpoint.RoutePattern.RawText} → {(int)response.StatusCode}");
            }
        }
    }

    [Fact]
    public async Task Health_is_for_administrators_only()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var user = await factory.CreateUserAsync("ayse", AppRoles.User);
        var familyAdmin = await factory.CreateUserAsync("ebeveyn", AppRoles.FamilyAdmin);

        using var anonymous = await SendAsync(client, "/health", anonymous: true); // tarayıcı isteği: giriş sayfasına
        Assert.Equal(HttpStatusCode.Redirect, anonymous.StatusCode);
        Assert.StartsWith("/account/login", anonymous.Headers.Location!.AbsolutePath, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, "/health", user)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, "/health", familyAdmin)).StatusCode);
        var admin = await SendAsync(client, "/health");
        Assert.Contains(admin.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable }); // FFmpeg yoksa 503
        Assert.Contains("\"database\"", await admin.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task User_without_library_access_cannot_reach_its_content_by_id()
    {
        using var media = new TemporaryDirectory("mm-acl-");
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var seed = await SeedAsync(factory, media.Path, rating: null);
        var granted = await factory.CreateUserAsync("ayse", AppRoles.User, libraryIds: seed.LibraryId);
        var outsider = await factory.CreateUserAsync("mehmet", AppRoles.User);

        // Yönetici ve erişimi olan kullanıcı: içerik açılır (pozitif kontrol).
        foreach (var userId in new Guid?[] { null, granted })
        {
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, $"/items/{seed.ItemId}", userId)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, $"/play/{seed.ItemId}", userId)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, $"/libraries/{seed.LibraryId}", userId)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, $"/api/stream/{seed.FileId}", userId)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, $"/api/img/{seed.ItemId}/poster", userId)).StatusCode);
        }

        // Erişimi olmayan kullanıcı: içerik "yok"tur (404), menüde ve ana sayfada görünmez.
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, $"/items/{seed.ItemId}", outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, $"/play/{seed.ItemId}", outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, $"/libraries/{seed.LibraryId}", outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, $"/api/stream/{seed.FileId}", outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, $"/api/img/{seed.ItemId}/poster", outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ReportProgressAsync(client, seed.FileId, outsider)).StatusCode);
        var home = await (await SendAsync(client, "/", outsider)).Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain(seed.LibraryId.ToString(), home, StringComparison.Ordinal);
        Assert.DoesNotContain("Erişim Filmi", home, StringComparison.Ordinal);
        var libraries = await (await SendAsync(client, "/libraries", outsider)).Content.ReadAsStringAsync(Ct);
        Assert.Contains("Henüz erişebildiğiniz kütüphane yok", libraries, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Regular_users_see_no_management_tools_or_server_paths()
    {
        using var media = new TemporaryDirectory("mm-acl-");
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var seed = await SeedAsync(factory, media.Path, rating: null);
        var user = await factory.CreateUserAsync("ayse", AppRoles.User, libraryIds: seed.LibraryId);

        var list = await (await SendAsync(client, "/libraries", user)).Content.ReadAsStringAsync(Ct);
        var detail = await (await SendAsync(client, $"/libraries/{seed.LibraryId}", user)).Content.ReadAsStringAsync(Ct);
        var adminDetail = await (await SendAsync(client, $"/libraries/{seed.LibraryId}")).Content.ReadAsStringAsync(Ct);

        Assert.Contains("Erişim Filmi", detail, StringComparison.Ordinal);
        Assert.DoesNotContain("create-library", list, StringComparison.Ordinal);
        foreach (var html in new[] { list, detail })
        {
            Assert.DoesNotContain(media.Path, html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("scan-library", html, StringComparison.Ordinal);
            Assert.DoesNotContain("add-folder", html, StringComparison.Ordinal);
        }

        Assert.Contains("scan-library", adminDetail, StringComparison.Ordinal);
        Assert.Contains(media.Path, adminDetail, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("7+", HttpStatusCode.OK)]
    [InlineData("13+", HttpStatusCode.OK)]
    [InlineData("16+", HttpStatusCode.NotFound)]
    [InlineData("18+", HttpStatusCode.NotFound)]
    public async Task Child_account_cannot_open_content_above_its_age_limit(string rating, HttpStatusCode expected)
    {
        using var media = new TemporaryDirectory("mm-acl-");
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var seed = await SeedAsync(factory, media.Path, rating);
        var child = await factory.CreateUserAsync("cocuk", AppRoles.Child, maxRatingAge: 13, libraryIds: seed.LibraryId);

        Assert.Equal(expected, (await SendAsync(client, $"/items/{seed.ItemId}", child)).StatusCode);
        Assert.Equal(expected, (await SendAsync(client, $"/api/stream/{seed.FileId}", child)).StatusCode);
        Assert.Equal(expected, (await SendAsync(client, $"/api/img/{seed.ItemId}/poster", child)).StatusCode);
        var library = await (await SendAsync(client, $"/libraries/{seed.LibraryId}", child)).Content.ReadAsStringAsync(Ct);
        Assert.Equal(expected == HttpStatusCode.OK, library.Contains("Erişim Filmi", StringComparison.Ordinal));
    }

    /// <summary>
    /// İB 6.4a: dizi sayfası, bölüm sayfası, bölüm akışı ve görseli. Bölümün kendi derecesi yoksa dizinin derecesi geçerlidir;
    /// kütüphane erişimi olmayan kullanıcı diziyi de bölümü de bulamaz.
    /// </summary>
    [Theory]
    [InlineData("13+", HttpStatusCode.OK)]
    [InlineData("18+", HttpStatusCode.NotFound)]
    public async Task Series_and_episodes_follow_library_access_and_the_series_rating(string rating, HttpStatusCode expectedForChild)
    {
        using var media = new TemporaryDirectory("mm-acl-");
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var seed = await SeedSeriesAsync(factory, media.Path, rating);
        var child = await factory.CreateUserAsync("cocuk", AppRoles.Child, maxRatingAge: 13, libraryIds: seed.LibraryId);
        var outsider = await factory.CreateUserAsync("mehmet", AppRoles.User);

        foreach (var (userId, expected) in new[] { ((Guid?)null, HttpStatusCode.OK), (child, expectedForChild), (outsider, HttpStatusCode.NotFound) })
        {
            Assert.Equal(expected, (await SendAsync(client, $"/series/{seed.ItemId}", userId)).StatusCode);
            Assert.Equal(expected, (await SendAsync(client, $"/items/{seed.EpisodeId}", userId)).StatusCode);
            Assert.Equal(expected, (await SendAsync(client, $"/api/stream/{seed.FileId}", userId)).StatusCode);
        }
    }

    private static async Task<SeriesSeed> SeedSeriesAsync(MediaManagerWebFactory factory, string folderPath, string rating)
    {
        Directory.CreateDirectory(Path.Combine(folderPath, "Dizi", "Season 01"));
        await File.WriteAllBytesAsync(Path.Combine(folderPath, "Dizi", "Season 01", "Dizi S01E01.mp4"), new byte[512], Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var now = DateTime.UtcNow;

        var library = MediaLibrary.Create("Diziler", LibraryKind.TvShows, now);
        var folder = library.AddFolder(folderPath, now);
        folder.UpdateStatus(SourceStatus.Online, now);
        var series = new Series(library.Id, "Erişim Dizisi", 2024, now);
        series.SetContentRating(await db.ContentRatings.Where(r => r.Code == rating).Select(r => r.Id).SingleAsync(Ct), now);
        var season = new Season(library.Id, series.Id, 1, now);
        var episode = new Episode(library.Id, series.Id, season.Id, 1, null, null, "Pilot", now);
        var file = episode.AddFile(folder.Id, @"Dizi\Season 01\Dizi S01E01.mp4", 512, now);
        db.MediaLibraries.Add(library);
        db.MediaItems.AddRange(series, season, episode);
        await db.SaveChangesAsync(Ct);
        return new SeriesSeed(library.Id, series.Id, episode.Id, file.Id);
    }

    private sealed record SeriesSeed(Guid LibraryId, Guid ItemId, Guid EpisodeId, Guid FileId);

    private static IEnumerable<RouteEndpoint> RouteEndpoints(MediaManagerWebFactory factory) =>
        factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<StaticAssetDescriptor>() is null);

    /// <summary>Rota şablonundaki parametreleri örnek değerlerle doldurur.</summary>
    private static string SampleUrl(string pattern) =>
        RouteParameter().Replace(pattern, match => match.Groups["constraint"].Value switch
        {
            ":guid" => Guid.CreateVersion7().ToString(),
            ":int" => "404",
            ":file" => "dosya.txt",
            _ => "poster",
        });

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string url, Guid? userId = null, bool anonymous = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("text/html");
        if (anonymous)
        {
            request.Headers.Add(MediaManagerWebFactory.AnonymousHeader, "1");
        }
        else if (userId is { } id)
        {
            request.Headers.Add(MediaManagerWebFactory.UserHeader, id.ToString());
        }

        return await client.SendAsync(request, Ct);
    }

    private static async Task<HttpResponseMessage> ReportProgressAsync(HttpClient client, Guid fileId, Guid userId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/progress")
        {
            Content = JsonContent.Create(new { FileId = fileId, PositionSeconds = 30 }),
        };
        request.Headers.Add("X-MM-Request", "1");
        request.Headers.Add(MediaManagerWebFactory.UserHeader, userId.ToString());
        return await client.SendAsync(request, Ct);
    }

    /// <summary>Çevrimiçi klasörde oynatılabilir dosyası ve posteri olan tek bir film; <paramref name="rating"/> yaş sınırı kodu.</summary>
    private static async Task<Seed> SeedAsync(MediaManagerWebFactory factory, string folderPath, string? rating)
    {
        await File.WriteAllBytesAsync(Path.Combine(folderPath, "Erişim Filmi.mp4"), new byte[512], Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var paths = scope.ServiceProvider.GetRequiredService<AppPaths>();
        var now = DateTime.UtcNow;

        var library = MediaLibrary.Create("Erişim Kütüphanesi", LibraryKind.Movies, now);
        var folder = library.AddFolder(folderPath, now);
        folder.UpdateStatus(SourceStatus.Online, now);
        var movie = new Movie(library.Id, "Erişim Filmi", 2024, now);
        var file = movie.AddFile(folder.Id, "Erişim Filmi.mp4", 512, now);
        if (rating is not null)
        {
            movie.SetContentRating(await db.ContentRatings.Where(r => r.Code == rating).Select(r => r.Id).SingleAsync(Ct), now);
        }

        db.MediaLibraries.Add(library);
        db.MediaItems.Add(movie);
        db.Artworks.Add(Artwork.Create(movie.Id, ArtworkType.Poster, ArtworkSource.User, @"artwork\acl\poster.webp", 600, 900, now));
        await db.SaveChangesAsync(Ct);

        var posterPath = Path.Combine(paths.Cache, @"artwork\acl\poster.webp");
        Directory.CreateDirectory(Path.GetDirectoryName(posterPath)!);
        await File.WriteAllBytesAsync(posterPath, [1, 2, 3], Ct);
        return new Seed(library.Id, movie.Id, file.Id);
    }

    [GeneratedRegex(@"\{\*{0,2}\w+(?<constraint>:\w+)?\}")]
    private static partial Regex RouteParameter();

    private sealed record Seed(Guid LibraryId, Guid ItemId, Guid FileId);
}
