using System.Net;
using MediaManager.Application.Users;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MediaManager.Web.Tests.Integration.UserManagementTests;

namespace MediaManager.Web.Tests.Integration;

/// <summary>
/// Kütüphane ayarları: ad değiştirme, klasör çıkarma, kütüphane silme (İB 6.1; P0 §6). Silme ve klasör çıkarma onay kutusu ve
/// yeniden kimlik doğrulama ister; diskteki dosyalara dokunulmaz.
/// </summary>
public sealed class LibrarySettingsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_administrators_see_library_settings()
    {
        using var factory = new MediaManagerWebFactory();
        var libraryId = await factory.CreateLibraryAsync("Filmler", @"D:\Filmler");
        var user = await factory.CreateUserAsync("ayse", AppRoles.User, libraryIds: libraryId);
        using var admin = ClientFor(factory, null);
        using var regular = ClientFor(factory, user);

        Assert.Contains("delete-library", await admin.GetStringAsync($"/libraries/{libraryId}", Ct), StringComparison.Ordinal);
        var userHtml = await regular.GetStringAsync($"/libraries/{libraryId}", Ct);
        Assert.DoesNotContain("delete-library", userHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("rename-library", userHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("remove-folder", userHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rename_and_confirmed_folder_removal_and_deletion()
    {
        using var media = new TemporaryDirectory("mm-lib-");
        await File.WriteAllBytesAsync(Path.Combine(media.Path, "Film (2010).mkv"), new byte[16], Ct);
        using var factory = new MediaManagerWebFactory();
        var libraryId = await factory.CreateLibraryAsync("Filmler", media.Path);
        using var admin = ClientFor(factory, null);

        using (var renamed = await HtmlForms.SubmitAsync(admin, $"/libraries/{libraryId}", "rename-library", new Dictionary<string, string> { ["RenameForm.Name"] = "Sinema" }, Ct))
        {
            Assert.Contains("Kütüphane adı değiştirildi.", await renamed.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        var folderId = await FolderIdAsync(factory, libraryId);
        using (var unconfirmed = await HtmlForms.SubmitAsync(admin, $"/libraries/{libraryId}", "remove-folder", new Dictionary<string, string> { ["FolderId"] = folderId.ToString() }, Ct))
        {
            Assert.Contains("İşlem için onay kutusunu işaretleyin.", await unconfirmed.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        using (var removed = await HtmlForms.SubmitAsync(admin, $"/libraries/{libraryId}", "remove-folder",
                   new Dictionary<string, string> { ["FolderId"] = folderId.ToString(), ["ConfirmRemoval"] = "true" }, Ct))
        {
            Assert.Contains("Klasör kütüphaneden çıkarıldı.", await removed.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        using var deleted = await HtmlForms.SubmitAsync(admin, $"/libraries/{libraryId}", "delete-library", new Dictionary<string, string> { ["ConfirmDelete"] = "true" }, Ct);
        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);
        Assert.Contains("libraries?deleted=true", deleted.Headers.Location!.ToString(), StringComparison.Ordinal);
        Assert.Contains("Kütüphane silindi.", await admin.GetStringAsync("/libraries?deleted=true", Ct), StringComparison.Ordinal);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        Assert.Equal(0, await db.MediaLibraries.CountAsync(Ct));
        Assert.True(File.Exists(Path.Combine(media.Path, "Film (2010).mkv")), "Diskteki dosyalara dokunulmamalı");
    }

    [Fact]
    public async Task Deleting_a_library_requires_recent_authentication()
    {
        var clock = new FixedTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new MediaManagerWebFactory()
            .WithRealAuthentication()
            .WithServices(services => services.AddSingleton<TimeProvider>(clock));
        var libraryId = await factory.CreateLibraryAsync("Filmler", @"D:\Filmler");
        using var admin = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        using (await SignInAsync(admin, MediaManagerWebFactory.TestUserName, MediaManagerWebFactory.TestPassword))
        {
        }

        clock.Now = clock.Now.AddMinutes(11);
        using var response = await HtmlForms.SubmitAsync(admin, $"/libraries/{libraryId}", "delete-library", new Dictionary<string, string> { ["ConfirmDelete"] = "true" }, Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("account/reauth", response.Headers.Location!.ToString(), StringComparison.Ordinal);
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<MediaDbContext>().MediaLibraries.CountAsync(Ct));
    }

    private static async Task<Guid> FolderIdAsync(MediaManagerWebFactory factory, Guid libraryId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MediaDbContext>().LibraryFolders.Where(f => f.LibraryId == libraryId).Select(f => f.Id).SingleAsync(Ct);
    }
}
