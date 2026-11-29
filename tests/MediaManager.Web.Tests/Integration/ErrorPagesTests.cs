using System.Net;
using MediaManager.Application.Abstractions;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Merkezi hata yönetimi ve hata sayfaları (İB 4.5, CLAUDE.md §4).</summary>
public sealed class ErrorPagesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unknown_page_shows_the_localized_not_found_page_in_the_shell()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(PageRequest("/olmayan/sayfa"), Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("<h1 class=\"h4 mb-2\">Sayfa bulunamadı</h1>", html, StringComparison.Ordinal);
        Assert.Contains("mm-sidebar", html, StringComparison.Ordinal);
        Assert.Contains("Ana sayfaya dön", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_library_renders_not_found_with_404()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(PageRequest($"/libraries/{Guid.CreateVersion7()}"), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("Sayfa bulunamadı", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/api/olmayan")]
    [InlineData("/api/stream/00000000-0000-0000-0000-000000000000")]
    public async Task Api_responses_are_not_turned_into_html_pages(string url)
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(PageRequest(url), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("Sayfa bulunamadı", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Non_browser_requests_get_a_plain_404()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/olmayan/sayfa", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("Sayfa bulunamadı", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unhandled_exception_shows_error_page_with_correlation_id_and_no_details()
    {
        using var factory = new MediaManagerWebFactory()
            .WithServices(services => services.AddSingleton<ICurrentUser, ThrowingCurrentUser>());
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(PageRequest("/"), Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("Bir şeyler ters gitti", html, StringComparison.Ordinal);
        var correlationId = Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
        Assert.Contains($"<code>{correlationId}</code>", html, StringComparison.Ordinal);

        // Yığın izi, istisna türü veya mesajı kullanıcıya gösterilmez; hata düzeni veritabanına erişmez (menü yok).
        Assert.DoesNotContain(ThrowingCurrentUser.SecretMessage, html, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", html, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", html, StringComparison.Ordinal);
        Assert.DoesNotContain("mm-sidebar", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Error_page_follows_the_selected_language()
    {
        using var factory = new MediaManagerWebFactory()
            .WithServices(services => services.AddSingleton<ICurrentUser, ThrowingCurrentUser>());
        using var client = factory.CreateClient();
        using var request = PageRequest("/");
        request.Headers.Add("Cookie", ".AspNetCore.Culture=c%3Den-US%7Cuic%3Den-US");

        var html = await (await client.SendAsync(request, Ct)).Content.ReadAsStringAsync(Ct);

        Assert.Contains("Something went wrong", html, StringComparison.Ordinal);
        Assert.Contains("Error ID", html, StringComparison.Ordinal);
        Assert.Contains("<html lang=\"en\"", html, StringComparison.Ordinal);
    }

    private static HttpRequestMessage PageRequest(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("text/html,application/xhtml+xml");
        return request;
    }

    private sealed class ThrowingCurrentUser : ICurrentUser
    {
        public const string SecretMessage = "gizli-ic-ayrinti-42";

        public Guid UserId => throw new InvalidOperationException(SecretMessage);
    }
}
