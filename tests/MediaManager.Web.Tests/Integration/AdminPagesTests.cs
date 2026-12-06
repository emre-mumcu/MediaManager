using System.Net;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Users;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Yönetim sayfaları (İB 10.1–10.3): yalnızca SuperAdmin/Admin.</summary>
public sealed class AdminPagesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/admin", "Yönetim paneli")]
    [InlineData("/admin/server", "Sunucu bilgisi")]
    [InlineData("/admin/settings", "Sunucu ayarları")]
    [InlineData("/admin/audit", "Denetim kaydı")]
    [InlineData("/admin/backup", "Yedekleme")]
    [InlineData("/admin/storage", "Depolama")]
    public async Task Administrators_see_the_page_and_users_are_refused(string url, string heading)
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var admin = await factory.CreateUserAsync("yonetici", AppRoles.Admin);
        var user = await factory.CreateUserAsync("ayse", AppRoles.User);

        using (var response = await GetAsync(client, url, admin))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains(heading, await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        using (var response = await GetAsync(client, url, user))
        {
            Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        }
    }


    /// <summary>İB 10.3: log dosyası yalnızca kalıba uyan adla ve yalnızca yöneticiye indirilir; istemci yol gönderemez.</summary>
    [Fact]
    public async Task Log_files_download_by_name_only_for_administrators()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var admin = await factory.CreateUserAsync("yonetici", AppRoles.Admin);
        var user = await factory.CreateUserAsync("ayse", AppRoles.User);
        var logs = factory.Services.GetRequiredService<AppPaths>().Logs;
        Directory.CreateDirectory(logs);
        await File.WriteAllTextAsync(Path.Combine(logs, "mm-20260101.log"), "satır", Ct);
        await File.WriteAllTextAsync(Path.Combine(logs, "secret.txt"), "gizli", Ct);

        using (var response = await GetAsync(client, "/admin/logs/mm-20260101.log", admin))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("satır", await response.Content.ReadAsStringAsync(Ct));
        }

        Assert.Contains("mm-20260101.log", await (await GetAsync(client, "/admin/audit", admin)).Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        foreach (var name in new[] { "secret.txt", "..%2Fmm-20260101.log", "mm-20990101.log" })
        {
            using var response = await GetAsync(client, "/admin/logs/" + name, admin);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        using (var response = await GetAsync(client, "/admin/logs/mm-20260101.log", user))
        {
            Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        }
    }

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string url, Guid userId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(MediaManagerWebFactory.UserHeader, userId.ToString());
        return await client.SendAsync(request, Ct);
    }
}
