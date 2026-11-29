using System.Net;
using System.Text.RegularExpressions;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Tema tercihi: koyu (varsayılan), açık, sistem; yanıp sönmeyi önleyen çizim (İB 4.3, ADR-0030).</summary>
public sealed partial class ThemeTests
{
    private const string ThemeCookie = "mm.theme";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null, "dark", "dark")]
    [InlineData("dark", "dark", "dark")]
    [InlineData("light", "light", "light")]
    [InlineData("system", "dark", "system")]
    [InlineData("LIGHT", "light", "light")]
    [InlineData("neon", "dark", "dark")]
    public async Task Server_renders_the_theme_from_the_cookie(string? cookie, string bootstrapTheme, string mode)
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"{ThemeCookie}={cookie}");
        }

        var html = await (await client.SendAsync(request, Ct)).Content.ReadAsStringAsync(Ct);

        Assert.Matches($"<html lang=\"tr\" data-bs-theme=\"{bootstrapTheme}\" data-mm-theme=\"{mode}\">", html);
    }

    [Fact]
    public async Task Theme_script_runs_synchronously_in_head_before_the_stylesheets()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/", Ct);
        var head = html[..html.IndexOf("</head>", StringComparison.Ordinal)];

        var script = ThemeInitScript().Match(head);
        Assert.True(script.Success, "theme-init.js <head> içinde olmalı.");
        Assert.DoesNotMatch("defer|async|type=\"module\"", script.Value);
        Assert.True(script.Index < head.IndexOf("rel=\"stylesheet\"", StringComparison.Ordinal));

        using var js = await client.GetAsync(script.Groups["src"].Value, Ct);
        Assert.Equal(HttpStatusCode.OK, js.StatusCode);
        Assert.Contains("prefers-color-scheme", await js.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Theme_picker_marks_the_current_mode_and_is_localized()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("Cookie", $"{ThemeCookie}=system; .AspNetCore.Culture=c%3Den-US%7Cuic%3Den-US");

        var html = await (await client.SendAsync(request, Ct)).Content.ReadAsStringAsync(Ct);

        Assert.Contains("action=\"theme\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Choose theme\"", html, StringComparison.Ordinal);
        Assert.Matches("value=\"system\"\\s+class=\"dropdown-item[^\"]*active\" aria-current=\"true\"", html);
        Assert.Matches("value=\"dark\"\\s+class=\"dropdown-item[^\"]*\"\\s*>", html);
        Assert.Contains("Dark", html, StringComparison.Ordinal);
        Assert.Contains("Light", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Choosing_a_theme_sets_the_cookie_and_returns_to_the_page()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await HtmlForms.PostAsync(client, "/", "/theme", new Dictionary<string, string>
        {
            ["theme"] = "light",
            ["returnUrl"] = "/not-found",
        }, Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/not-found", response.Headers.Location?.OriginalString);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith(ThemeCookie, StringComparison.Ordinal));
        Assert.StartsWith($"{ThemeCookie}=light;", cookie, StringComparison.Ordinal);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("expires=", cookie, StringComparison.OrdinalIgnoreCase);

        Assert.Contains("data-bs-theme=\"light\"", await client.GetStringAsync("/", Ct), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("neon")]
    [InlineData("")]
    public async Task Unknown_theme_is_rejected(string theme)
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await HtmlForms.PostAsync(client, "/", "/theme", new Dictionary<string, string>
        {
            ["theme"] = theme,
            ["returnUrl"] = "/",
        }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task External_return_url_redirects_home()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await HtmlForms.PostAsync(client, "/", "/theme", new Dictionary<string, string>
        {
            ["theme"] = "dark",
            ["returnUrl"] = "//example.com",
        }, Ct);

        Assert.Equal("/", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Theme_change_without_antiforgery_token_is_rejected()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["theme"] = "light" });

        using var response = await client.PostAsync("/theme", content, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [GeneratedRegex("<script[^>]*src=\"(?<src>[^\"]*theme-init[^\"]*\\.js)\"[^>]*>")]
    private static partial Regex ThemeInitScript();
}
