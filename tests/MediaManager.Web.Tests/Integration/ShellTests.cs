using System.Text.RegularExpressions;
using MediaManager.Application.Libraries;
using MediaManager.Domain.Libraries;
using MediaManager.Testing;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Uygulama kabuğu: menü, mobil gezinme, "İçeriğe atla" ve menü daraltma durumu (İB 4.2).</summary>
public sealed partial class ShellTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Shell_renders_sidebar_topbar_bottom_nav_and_library_panel()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/", Ct);

        Assert.Matches("class=\"mm-shell\\s*\"", html);
        Assert.Contains("<nav class=\"mm-sidebar\" id=\"mm-sidebar\" aria-label=\"Ana gezinme\"", html, StringComparison.Ordinal);
        Assert.Contains("<header class=\"mm-topbar\">", html, StringComparison.Ordinal);
        Assert.Contains("<main id=\"main-content\" class=\"mm-content\" tabindex=\"-1\">", html, StringComparison.Ordinal);
        Assert.Contains("<nav class=\"mm-bottom-nav\" aria-label=\"Alt gezinme\"", html, StringComparison.Ordinal);
        Assert.Contains("data-bs-target=\"#mm-library-menu\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"mm-library-menu\"", html, StringComparison.Ordinal);
        Assert.Contains("Henüz kütüphane yok", html, StringComparison.Ordinal);
        Assert.Contains("MediaManager", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Libraries_appear_in_both_menus_and_the_current_one_is_active()
    {
        using var media = new TemporaryDirectory("mm-shell-");
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var libraryId = await CreateLibraryAsync(factory, "Çizgi Filmler", media.Path);

        var html = await client.GetStringAsync($"/libraries/{libraryId}", Ct);

        var links = LibraryLink().Matches(html).Select(match => match.Value).ToList();
        Assert.Equal(2, links.Count);
        Assert.All(links, link => Assert.Contains("active", link, StringComparison.Ordinal));
        Assert.Contains("bi-film", html, StringComparison.Ordinal);
        Assert.Single(links, link => link.Contains("data-enhance-nav=\"false\"", StringComparison.Ordinal));
        Assert.Contains("<span class=\"mm-nav-label\">Çizgi Filmler</span>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Henüz kütüphane yok", html, StringComparison.Ordinal);

        // Bu sayfada "Ana sayfa" etkin değildir.
        Assert.DoesNotMatch("<a href=\"\" class=\"mm-nav-link active\"", html);
    }

    [Fact]
    public async Task Home_link_is_active_on_the_home_page()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/", Ct);

        Assert.Matches("<a[^>]*class=\"mm-nav-link active\"[^>]*>\\s*<i class=\"bi bi-house-door\"", html);
    }

    [Theory]
    [InlineData("/", "/#main-content")]
    [InlineData("/not-found?x=1", "/not-found?x=1#main-content")]
    public async Task Skip_link_targets_main_content_on_the_current_page(string url, string expectedHref)
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync(url, Ct);

        var skipLink = SkipLink().Match(html);
        Assert.True(skipLink.Success);
        Assert.Equal(expectedHref, System.Net.WebUtility.HtmlDecode(skipLink.Groups["href"].Value));
        Assert.True(html.IndexOf("mm-skip-link", StringComparison.Ordinal) < html.IndexOf("mm-sidebar", StringComparison.Ordinal),
            "İçeriğe atla bağlantısı sayfadaki ilk odaklanabilir öğe olmalıdır.");
    }

    [Fact]
    public async Task Sidebar_state_comes_from_the_cookie()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var expanded = await client.GetStringAsync("/", Ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("Cookie", "mm.sidebar=collapsed");
        var collapsed = await (await client.SendAsync(request, Ct)).Content.ReadAsStringAsync(Ct);

        Assert.DoesNotContain("is-collapsed", expanded, StringComparison.Ordinal);
        Assert.Contains("aria-expanded=\"true\" aria-label=\"Menüyü daralt\"", expanded, StringComparison.Ordinal);
        Assert.Contains("class=\"mm-shell is-collapsed\"", collapsed, StringComparison.Ordinal);
        Assert.Contains("aria-expanded=\"false\" aria-label=\"Menüyü genişlet\"", collapsed, StringComparison.Ordinal);
        Assert.Contains("data-mm-cookie=\"mm.sidebar\" data-mm-cookie-value=\"collapsed\"", expanded, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Shell_texts_follow_the_selected_language()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("Cookie", ".AspNetCore.Culture=c%3Dde-DE%7Cuic%3Dde-DE");

        var html = await (await client.SendAsync(request, Ct)).Content.ReadAsStringAsync(Ct);

        Assert.Contains("Zum Inhalt springen", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Hauptnavigation\"", html, StringComparison.Ordinal);
        Assert.Contains("Startseite", html, StringComparison.Ordinal);
        Assert.Contains("Bibliotheken", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Schließen\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Library_names_in_the_menu_are_html_encoded()
    {
        using var media = new TemporaryDirectory("mm-shell-");
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        await CreateLibraryAsync(factory, "<script>alert(1)</script>", media.Path);

        var html = await client.GetStringAsync("/", Ct);

        Assert.DoesNotContain("<script>alert(1)</script>", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html, StringComparison.Ordinal);
    }

    private static async Task<Guid> CreateLibraryAsync(MediaManagerWebFactory factory, string name, string folder)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<LibraryService>()
            .CreateAsync(name, LibraryKind.Movies, folder, Ct);
        Assert.True(result.Succeeded, result.Error?.ToString());
        return result.Id!.Value;
    }

    [GeneratedRegex("<a[^>]*mm-nav-link[^>]*href=\"libraries/[^\"]+\"[^>]*>|<a[^>]*href=\"libraries/[^\"]+\"[^>]*mm-nav-link[^>]*>")]
    private static partial Regex LibraryLink();

    [GeneratedRegex("<a class=\"mm-skip-link visually-hidden-focusable\" href=\"(?<href>[^\"]+)\" data-enhance-nav=\"false\"")]
    private static partial Regex SkipLink();
}
