using System.Net;
using MediaManager.Application.Users;
using MediaManager.Web.Tests.Infrastructure;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Yönetim paneli ve sunucu bilgisi (İB 10.1): yalnızca SuperAdmin/Admin.</summary>
public sealed class AdminPagesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/admin", "Yönetim paneli")]
    [InlineData("/admin/server", "Sunucu bilgisi")]
    [InlineData("/admin/settings", "Sunucu ayarları")]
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

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string url, Guid userId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(MediaManagerWebFactory.UserHeader, userId.ToString());
        return await client.SendAsync(request, Ct);
    }
}
