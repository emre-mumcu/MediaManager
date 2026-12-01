using System.Net;
using System.Text.RegularExpressions;
using MediaManager.Application.Users;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MediaManager.Web.Tests.Integration.UserManagementTests;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Düzenleme sayfası ve toplu düzenleme (İB 6.5b); yetki: Admin ve erişebildiği kütüphanede FamilyAdmin (K2).</summary>
public sealed partial class MetadataEditPagesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Editing_saves_values_locks_changed_fields_and_returns_to_the_item()
    {
        using var factory = new MediaManagerWebFactory();
        var (libraryId, itemId, _) = await SeedAsync(factory);
        using var admin = ClientFor(factory, null);

        var form = await admin.GetStringAsync($"/items/{itemId}/edit", Ct);
        Assert.Contains("name=\"Form.Locks[Title]\"", form, StringComparison.Ordinal);
        var version = Version().Match(form).Groups["v"].Value;

        using var response = await HtmlForms.SubmitAsync(admin, $"/items/{itemId}/edit", "edit-metadata", new Dictionary<string, string>
        {
            ["Form.Version"] = version,
            ["Form.Title"] = "Elle Başlık",
            ["Form.Year"] = "2010",
            ["Form.Genres"] = "Dram, Komedi",
            ["Form.Actors"] = "Oyuncu Bir | Rol\nOyuncu İki",
            ["Form.Countries"] = "Türkiye",
        }, Ct);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.EndsWith($"/items/{itemId}?edited=true", response.Headers.Location!.OriginalString, StringComparison.Ordinal);
        var page = await admin.GetStringAsync(response.Headers.Location, Ct);
        Assert.Contains("Bilgiler kaydedildi.", page, StringComparison.Ordinal);
        Assert.Contains("Elle Başlık", page, StringComparison.Ordinal);
        Assert.Contains("Oyuncu İki", page, StringComparison.Ordinal);

        await using var scope = factory.Services.CreateAsyncScope();
        var item = await scope.ServiceProvider.GetRequiredService<MediaDbContext>().MediaItems.SingleAsync(i => i.Id == itemId, Ct);
        Assert.Equal(MetadataField.Title | MetadataField.Genres | MetadataField.People | MetadataField.Countries, item.LockedFields);
        Assert.Equal(libraryId, item.LibraryId);
    }

    [Fact]
    public async Task Invalid_year_and_unknown_country_show_localized_errors()
    {
        using var factory = new MediaManagerWebFactory();
        var (_, itemId, _) = await SeedAsync(factory);
        using var admin = ClientFor(factory, null);
        var version = Version().Match(await admin.GetStringAsync($"/items/{itemId}/edit", Ct)).Groups["v"].Value;

        using var year = await HtmlForms.SubmitAsync(admin, $"/items/{itemId}/edit", "edit-metadata",
            new Dictionary<string, string> { ["Form.Version"] = version, ["Form.Title"] = "Film", ["Form.Year"] = "iki bin" }, Ct);
        Assert.Contains("Yıl bir sayı olmalıdır.", await year.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        using var country = await HtmlForms.SubmitAsync(admin, $"/items/{itemId}/edit", "edit-metadata",
            new Dictionary<string, string> { ["Form.Version"] = version, ["Form.Title"] = "Film", ["Form.Countries"] = "Atlantis" }, Ct);
        Assert.Contains("Ülke tanınmadı: Atlantis", await country.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_editors_see_the_edit_button_and_page()
    {
        using var factory = new MediaManagerWebFactory();
        var (libraryId, itemId, _) = await SeedAsync(factory);
        var user = await factory.CreateUserAsync("ayse", AppRoles.User, libraryIds: libraryId);
        var familyAdmin = await factory.CreateUserAsync("ebeveyn", AppRoles.FamilyAdmin, libraryIds: libraryId);
        var outsiderFamilyAdmin = await factory.CreateUserAsync("baska", AppRoles.FamilyAdmin);

        using var admin = ClientFor(factory, null);
        Assert.Contains($"href=\"items/{itemId}/edit\"", await admin.GetStringAsync($"/items/{itemId}", Ct), StringComparison.Ordinal);
        using var family = ClientFor(factory, familyAdmin);
        Assert.Equal(HttpStatusCode.OK, (await family.GetAsync($"/items/{itemId}/edit", Ct)).StatusCode);

        using var regular = ClientFor(factory, user);
        Assert.DoesNotContain("/edit\"", await regular.GetStringAsync($"/items/{itemId}", Ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await regular.GetAsync($"/items/{itemId}/edit", Ct)).StatusCode);
        using var outsider = ClientFor(factory, outsiderFamilyAdmin);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/items/{itemId}/edit", Ct)).StatusCode);
    }

    [Fact]
    public async Task Bulk_edit_adds_a_genre_to_the_selected_items()
    {
        using var factory = new MediaManagerWebFactory();
        var (libraryId, itemId, otherId) = await SeedAsync(factory);
        using var admin = ClientFor(factory, null);

        var page = await admin.GetStringAsync($"/libraries/{libraryId}?bulk=true", Ct);
        Assert.Contains($"name=\"Bulk.Items[{itemId}]\"", page, StringComparison.Ordinal);
        using var response = await HtmlForms.SubmitAsync(admin, $"/libraries/{libraryId}?bulk=true", "bulk-edit", new Dictionary<string, string>
        {
            [$"Bulk.Items[{itemId}]"] = "true",
            [$"Bulk.Items[{otherId}]"] = "true",
            ["Bulk.Action"] = "AddGenre",
            ["Bulk.Name"] = "Bilim Kurgu",
        }, Ct);

        Assert.Contains("2 içerik güncellendi.", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        Assert.Equal(2, await db.MediaItems.CountAsync(i => i.Genres.Any(g => g.Name == "Bilim Kurgu"), Ct));
    }

    [Fact]
    public async Task Only_editors_open_the_artwork_page_and_frame_preview()
    {
        using var factory = new MediaManagerWebFactory();
        var (libraryId, itemId, _) = await SeedAsync(factory);
        var user = await factory.CreateUserAsync("ayse", AppRoles.User, libraryIds: libraryId);

        using var admin = ClientFor(factory, null);
        Assert.Contains($"href=\"items/{itemId}/artwork\"", await admin.GetStringAsync($"/items/{itemId}", Ct), StringComparison.Ordinal);
        Assert.Contains("name=\"Upload\"", await admin.GetStringAsync($"/items/{itemId}/artwork", Ct), StringComparison.Ordinal);

        using var regular = ClientFor(factory, user);
        Assert.DoesNotContain("/artwork\"", await regular.GetStringAsync($"/items/{itemId}", Ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await regular.GetAsync($"/items/{itemId}/artwork", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await regular.GetAsync($"/api/img/{itemId}/preview?t=60", Ct)).StatusCode);
    }

    [Fact]
    public async Task Age_ratings_and_unmatched_media_are_managed_from_the_pages()
    {
        using var factory = new MediaManagerWebFactory();
        var (libraryId, itemId, _) = await SeedAsync(factory);
        var familyAdmin = await factory.CreateUserAsync("ebeveyn", AppRoles.FamilyAdmin, libraryIds: libraryId);
        using var admin = ClientFor(factory, null);

        Assert.Contains("name=\"Form.ContentRatingId\"", await admin.GetStringAsync($"/items/{itemId}/edit", Ct), StringComparison.Ordinal);
        Assert.Contains("Eşleşmemiş içerik yok", await admin.GetStringAsync("/libraries/unmatched", Ct), StringComparison.Ordinal);

        Guid seven;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            seven = await scope.ServiceProvider.GetRequiredService<MediaDbContext>().ContentRatings.Where(r => r.Code == "7+").Select(r => r.Id).SingleAsync(Ct);
        }

        using var saved = await HtmlForms.SubmitAsync(admin, $"/libraries/{libraryId}", "library-rating",
            new Dictionary<string, string> { ["DefaultRatingId"] = seven.ToString() }, Ct);
        Assert.Contains("Varsayılan yaş sınırı kaydedildi.", await saved.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            Assert.Equal(seven, await scope.ServiceProvider.GetRequiredService<MediaDbContext>().MediaLibraries
                .Where(l => l.Id == libraryId).Select(l => l.DefaultContentRatingId).SingleAsync(Ct));
        }

        using var family = ClientFor(factory, familyAdmin);
        Assert.Equal(HttpStatusCode.NotFound, (await family.GetAsync("/libraries/unmatched", Ct)).StatusCode);
    }

    private static async Task<(Guid LibraryId, Guid ItemId, Guid OtherId)> SeedAsync(MediaManagerWebFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var now = DateTime.UtcNow;
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, now);
        var folder = library.AddFolder(@"D:\Filmler", now);
        folder.UpdateStatus(SourceStatus.Online, now);
        var movie = new Movie(library.Id, "Film", 2010, now);
        movie.AddFile(folder.Id, "Film (2010).mkv", 1, now);
        var other = new Movie(library.Id, "Diğer", 2011, now);
        other.AddFile(folder.Id, "Diğer (2011).mkv", 1, now);
        db.MediaLibraries.Add(library);
        db.MediaItems.AddRange(movie, other);
        await db.SaveChangesAsync(Ct);
        return (library.Id, movie.Id, other.Id);
    }

    [GeneratedRegex("name=\"Form.Version\" value=\"(?<v>\\d+)\"")]
    private static partial Regex Version();
}
