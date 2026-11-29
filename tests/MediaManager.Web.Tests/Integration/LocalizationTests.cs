using System.Net;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Kültür seçimi ve dil seçici (İB 4.4, ADR-0029).</summary>
public sealed class LocalizationTests
{
    private const string CultureCookie = ".AspNetCore.Culture";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Default_language_is_turkish_even_if_the_browser_prefers_another()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.AcceptLanguage.ParseAdd("de-DE,de;q=0.9,en;q=0.8");

        using var response = await client.SendAsync(request, Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        Assert.Contains("<html lang=\"tr\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Dil seçin\"", html, StringComparison.Ordinal);
        Assert.Contains("tr-TR", response.Content.Headers.ContentLanguage);
    }

    [Theory]
    [InlineData("en-US", "en", "Choose language")]
    [InlineData("de-DE", "de", "Sprache wählen")]
    [InlineData("tr-TR", "tr", "Dil seçin")]
    public async Task Culture_cookie_selects_the_interface_language(string culture, string htmlLang, string label)
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("Cookie", $"{CultureCookie}=c%3D{culture}%7Cuic%3D{culture}");

        using var response = await client.SendAsync(request, Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        Assert.Contains($"<html lang=\"{htmlLang}\"", html, StringComparison.Ordinal);
        Assert.Contains($"aria-label=\"{label}\"", html, StringComparison.Ordinal);
        Assert.Contains(culture, response.Content.Headers.ContentLanguage);
    }

    [Fact]
    public async Task Unsupported_culture_cookie_falls_back_to_turkish()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("Cookie", $"{CultureCookie}=c%3Dfr-FR%7Cuic%3Dfr-FR");

        var html = await (await client.SendAsync(request, Ct)).Content.ReadAsStringAsync(Ct);

        Assert.Contains("<html lang=\"tr\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Language_picker_lists_supported_languages_in_their_own_names()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/", Ct);

        Assert.Contains("action=\"culture\"", html, StringComparison.Ordinal);
        Assert.Contains("value=\"en-US\" lang=\"en\"", html, StringComparison.Ordinal);
        Assert.Contains("English", html, StringComparison.Ordinal);
        Assert.Contains("Deutsch", html, StringComparison.Ordinal);
        Assert.Contains("Türkçe", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Choosing_a_language_sets_the_cookie_and_returns_to_the_page()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await HtmlForms.PostAsync(client, "/", "/culture", new Dictionary<string, string>
        {
            ["culture"] = "de-DE",
            ["returnUrl"] = "/not-found?x=1",
        }, Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/not-found?x=1", response.Headers.Location?.OriginalString);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith(CultureCookie, StringComparison.Ordinal));
        Assert.Contains("c%3Dde-DE%7Cuic%3Dde-DE", cookie, StringComparison.Ordinal);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);

        // Çerez istemcide saklanır; sonraki sayfa Almanca gelir.
        Assert.Contains("<html lang=\"de\"", await client.GetStringAsync("/", Ct), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://example.com/")]
    [InlineData("//example.com/")]
    [InlineData("/\\example.com/")]
    [InlineData("javascript:alert(1)")]
    [InlineData("")]
    public async Task Return_url_outside_the_application_redirects_home(string returnUrl)
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await HtmlForms.PostAsync(client, "/", "/culture", new Dictionary<string, string>
        {
            ["culture"] = "en-US",
            ["returnUrl"] = returnUrl,
        }, Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Unsupported_culture_is_rejected_without_setting_a_cookie()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await HtmlForms.PostAsync(client, "/", "/culture", new Dictionary<string, string>
        {
            ["culture"] = "fr-FR",
            ["returnUrl"] = "/",
        }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(response.Headers.TryGetValues("Set-Cookie", out var cookies)
            && cookies.Any(value => value.StartsWith(CultureCookie, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Culture_change_without_antiforgery_token_is_rejected()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["culture"] = "en-US",
            ["returnUrl"] = "/",
        });

        using var response = await client.PostAsync("/culture", content, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
