using System.Net;
using MediaManager.Application.Setup;
using MediaManager.Application.Users;
using MediaManager.Infrastructure.Identity;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>İlk kurulum sihirbazı ve kurulum kapısı (İB 5.2; Phase 5 kabul kriteri 1).</summary>
public sealed class SetupTests
{
    private const string LanAddress = "192.168.1.20";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Before_setup_every_page_redirects_to_setup_and_apis_are_unavailable()
    {
        using var factory = new MediaManagerWebFactory().WithoutSetup();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());

        foreach (var url in new[] { "/", "/libraries", $"/items/{Guid.CreateVersion7()}", "/olmayan" })
        {
            using var response = await client.SendAsync(PageRequest(url), Ct);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal("/setup", response.Headers.Location?.OriginalString);
        }

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync($"/api/img/{Guid.CreateVersion7()}/poster", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/css/app.css", Ct)).StatusCode);
    }

    [Fact]
    public async Task Setup_page_shows_the_form_and_the_data_folders_on_the_server_computer()
    {
        using var factory = new MediaManagerWebFactory().WithoutSetup();
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(PageRequest("/setup"), Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("name=\"_handler\" value=\"setup\"", html, StringComparison.Ordinal);
        Assert.Contains("İlk kurulum", html, StringComparison.Ordinal);
        Assert.Contains(factory.DataRoot, html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("autocomplete=\"new-password\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("mm-sidebar", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Setup_cannot_be_opened_or_submitted_from_another_computer()
    {
        using var factory = new MediaManagerWebFactory().WithoutSetup();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(MediaManagerWebFactory.RemoteAddressHeader, LanAddress);

        using var page = await client.SendAsync(PageRequest("/setup"), Ct);
        var html = await page.Content.ReadAsStringAsync(Ct);
        using var post = await client.PostAsync("/setup", new FormUrlEncodedContent(Fields("emre", "uzun-bir-parola", "uzun-bir-parola")), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, page.StatusCode);
        Assert.Contains("yalnızca sunucu bilgisayarından", html, StringComparison.Ordinal);
        Assert.DoesNotContain("value=\"setup\"", html, StringComparison.Ordinal);
        Assert.NotEqual(HttpStatusCode.Redirect, post.StatusCode);
        Assert.False(await AnyUserAsync(factory));
    }

    [Fact]
    public async Task Completing_setup_creates_the_super_admin_and_closes_setup_for_good()
    {
        using var factory = new MediaManagerWebFactory().WithoutSetup();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());

        using var response = await HtmlForms.SubmitAsync(client, "/setup", "setup", Fields("Emre", "uzun-bir-parola", "uzun-bir-parola", "en-US"), Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", new Uri(client.BaseAddress!, response.Headers.Location!).AbsolutePath);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = Assert.Single(await users.Users.ToListAsync(Ct));
            Assert.Equal(("Emre", "en-US"), (admin.UserName, admin.PreferredCulture));
            Assert.True(await users.IsInRoleAsync(admin, AppRoles.SuperAdmin));
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            Assert.True(await db.ServerSettings.AnyAsync(s => s.Key == SetupService.CompletedAtKey, Ct));
        }

        // Kurulumdan sonra oturumsuz ziyaretçi giriş sayfasına gider (İB 5.3). Kurulumda seçilen dil, dil seçmemiş istemcinin
        // varsayılanıdır; tarayıcı dili yine dikkate alınmaz.
        using var home = await client.SendAsync(PageRequest("/"), Ct);
        Assert.Equal(HttpStatusCode.Redirect, home.StatusCode);
        Assert.StartsWith("/account/login", new Uri(client.BaseAddress!, home.Headers.Location!).AbsolutePath, StringComparison.Ordinal);
        using var login = PageRequest("/account/login");
        login.Headers.AcceptLanguage.ParseAdd("de-DE");
        using var loginResponse = await client.SendAsync(login, Ct);
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        Assert.Contains("<html lang=\"en\"", await loginResponse.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        using var setupAgain = await client.SendAsync(PageRequest("/setup"), Ct);
        Assert.Equal(HttpStatusCode.NotFound, setupAgain.StatusCode);
        using var postAgain = await client.PostAsync("/setup", new FormUrlEncodedContent(Fields("ikinci", "uzun-bir-parola", "uzun-bir-parola")), Ct);
        Assert.Equal(HttpStatusCode.NotFound, postAgain.StatusCode);
    }

    [Fact]
    public async Task Errors_are_localized_and_passwords_are_not_echoed_back()
    {
        using var factory = new MediaManagerWebFactory().WithoutSetup();
        using var client = factory.CreateClient();

        using var response = await HtmlForms.SubmitAsync(client, "/setup", "setup", Fields("emre", "uzun-bir-parola", "baska-parola-123"), Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        Assert.Contains("Parolalar eşleşmiyor.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("uzun-bir-parola", html, StringComparison.Ordinal);
        Assert.DoesNotContain("baska-parola-123", html, StringComparison.Ordinal);
        Assert.Contains("value=\"emre\"", html, StringComparison.Ordinal);
        Assert.False(await AnyUserAsync(factory));
    }

    [Fact]
    public async Task After_setup_the_setup_page_is_gone()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(PageRequest("/setup"), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("Sayfa bulunamadı", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    private static Dictionary<string, string> Fields(string userName, string password, string confirm, string culture = "tr-TR") => new()
    {
        ["Form.UserName"] = userName,
        ["Form.DisplayName"] = userName,
        ["Form.Password"] = password,
        ["Form.ConfirmPassword"] = confirm,
        ["Form.Culture"] = culture,
        ["Form.FfmpegDirectory"] = string.Empty,
    };

    private static HttpRequestMessage PageRequest(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("text/html");
        return request;
    }

    private static async Task<bool> AnyUserAsync(MediaManagerWebFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MediaDbContext>().Users.AnyAsync(Ct);
    }
}
