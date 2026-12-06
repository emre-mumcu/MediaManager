using System.Net;
using MediaManager.Application.Users;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Photos;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace MediaManager.Web.Tests.Security;

/// <summary>
/// Galeri erişimi (Phase 8 kabul 5): zaman çizelgesi, albümler, görüntüleyici görseli ve bilgi paneli videolarla aynı kütüphane erişimi
/// ve ebeveyn kurallarına uyar. Rotalar <see cref="AccessControlTests"/> rota listesindedir.
/// </summary>
public sealed class GalleryAccessTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Gallery_follows_library_access()
    {
        using var media = new TemporaryDirectory("mm-gallery-");
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var seed = await SeedAsync(factory, media.Path, rating: null);
        var granted = await factory.CreateUserAsync("ayse", AppRoles.User, libraryIds: seed.LibraryId);
        var outsider = await factory.CreateUserAsync("mehmet", AppRoles.User);

        foreach (var userId in new Guid?[] { null, granted })
        {
            var timeline = await SendAsync(client, $"/photos/{seed.LibraryId}", userId);
            Assert.Equal(HttpStatusCode.OK, timeline.StatusCode);
            Assert.Contains($"data-mm-photo=\"{seed.PhotoId}\"", await timeline.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
            var albums = await (await SendAsync(client, $"/photos/{seed.LibraryId}/albums?path=2024", userId)).Content.ReadAsStringAsync(Ct);
            Assert.Contains($"data-mm-photo=\"{seed.PhotoId}\"", albums, StringComparison.Ordinal);
            Assert.DoesNotContain(media.Path, albums, StringComparison.OrdinalIgnoreCase);

            var view = await SendAsync(client, $"/api/photos/{seed.PhotoId}/view", userId);
            Assert.Equal(HttpStatusCode.OK, view.StatusCode);
            Assert.Equal("image/webp", view.Content.Headers.ContentType?.MediaType);
            var info = await (await SendAsync(client, $"/api/photos/{seed.PhotoId}/info", userId)).Content.ReadAsStringAsync(Ct);
            Assert.Contains("\"camera\":\"Canon EOS R6\"", info, StringComparison.Ordinal);
            Assert.DoesNotContain(media.Path.Replace(@"\", @"\\", StringComparison.Ordinal), info, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, $"/photos/{seed.LibraryId}", outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, $"/photos/{seed.LibraryId}/albums", outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, $"/api/photos/{seed.PhotoId}/view", outsider)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, $"/api/photos/{seed.PhotoId}/info", outsider)).StatusCode);
    }

    [Theory]
    [InlineData("7+", HttpStatusCode.OK)]
    [InlineData("18+", HttpStatusCode.NotFound)]
    public async Task Child_account_sees_only_photos_within_its_age_limit(string rating, HttpStatusCode expected)
    {
        using var media = new TemporaryDirectory("mm-gallery-");
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var seed = await SeedAsync(factory, media.Path, rating);
        var child = await factory.CreateUserAsync("cocuk", AppRoles.Child, maxRatingAge: 13, libraryIds: seed.LibraryId);

        Assert.Equal(expected, (await SendAsync(client, $"/api/photos/{seed.PhotoId}/view", child)).StatusCode);
        Assert.Equal(expected, (await SendAsync(client, $"/api/photos/{seed.PhotoId}/info", child)).StatusCode);
        var timeline = await (await SendAsync(client, $"/photos/{seed.LibraryId}", child)).Content.ReadAsStringAsync(Ct);
        Assert.Equal(expected == HttpStatusCode.OK, timeline.Contains(seed.PhotoId.ToString(), StringComparison.Ordinal));
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string url, Guid? userId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("text/html");
        if (userId is { } id)
        {
            request.Headers.Add(MediaManagerWebFactory.UserHeader, id.ToString());
        }

        return await client.SendAsync(request, Ct);
    }

    /// <summary>Çevrimiçi klasörde <c>2024\IMG_1.jpg</c> (gerçek JPEG) ve bilgileri; <paramref name="rating"/> kütüphanenin yaş sınırı.</summary>
    private static async Task<(Guid LibraryId, Guid PhotoId)> SeedAsync(MediaManagerWebFactory factory, string folderPath, string? rating)
    {
        Directory.CreateDirectory(Path.Combine(folderPath, "2024"));
        using (var bitmap = new SKBitmap(64, 48))
        {
            bitmap.Erase(SKColors.OrangeRed);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
            await File.WriteAllBytesAsync(Path.Combine(folderPath, "2024", "IMG_1.jpg"), data.ToArray(), Ct);
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var now = DateTime.UtcNow;
        var library = MediaLibrary.Create("Aile Fotoğrafları", LibraryKind.Photos, now);
        var folder = library.AddFolder(folderPath, now);
        folder.UpdateStatus(SourceStatus.Online, now);
        if (rating is not null)
        {
            library.SetDefaultContentRating(await db.ContentRatings.Where(r => r.Code == rating).Select(r => r.Id).SingleAsync(Ct));
        }

        var photo = new Photo(library.Id, "IMG_1", now);
        photo.AddFile(folder.Id, @"2024\IMG_1.jpg", 1000, now);
        photo.SetDateTaken(new DateTime(2024, 7, 14, 10, 0, 0));
        var metadata = new PhotoMetadata(photo.Id, "jpeg", isSupported: true);
        metadata.Update(new PhotoInfo(64, 48, 1, new DateTime(2024, 7, 14, 10, 0, 0), TakenAtSource.Exif, "Canon", "Canon EOS R6"));

        db.MediaLibraries.Add(library);
        db.MediaItems.Add(photo);
        db.PhotoMetadata.Add(metadata);
        await db.SaveChangesAsync(Ct);
        return (library.Id, photo.Id);
    }
}
