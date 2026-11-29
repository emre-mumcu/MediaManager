using System.Net;
using System.Text.RegularExpressions;
using MediaManager.Web.Tests.Infrastructure;

namespace MediaManager.Web.Tests.Integration;

/// <summary>
/// Derlenen tema katmanının (Styles/app.scss → css/app.css), yerel ikonların ve Inter yazı tipinin
/// uygulama tarafından sunulduğunu ve hiçbir harici kaynağa işaret etmediğini doğrular (İB 4.1, ADR-0003, ADR-0028).
/// </summary>
public sealed partial class ThemeAssetsTests
{
    private const string ThemeCss = "css/app.css";
    private const string IconsCss = "lib/bootstrap-icons-1.13.2/bootstrap-icons.min.css";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Compiled_theme_is_served_with_design_tokens_and_theme_classes()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(ThemeCss, Ct);
        var css = await response.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/css", response.Content.Headers.ContentType?.MediaType);
        Assert.Matches(@"--bs-primary:\s*#f2b544", css);
        Assert.Contains("--mm-accent", css, StringComparison.Ordinal);
        Assert.Contains("\"Inter\"", css, StringComparison.Ordinal);
        foreach (var themeClass in new[] { ".mm-shell", ".mm-poster", ".mm-thumb", ".mm-square", ".mm-progress", ".mm-player", ".btn-mm" })
        {
            Assert.Contains(themeClass, css, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(ThemeCss)]
    [InlineData(IconsCss)]
    public async Task Stylesheet_urls_are_local_and_resolve(string stylesheet)
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var css = await client.GetStringAsync(stylesheet, Ct);

        var urls = CssUrl().Matches(css)
            .Select(match => match.Groups["url"].Value)
            .Where(url => !url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(urls);
        Assert.DoesNotContain(urls, url => url.Contains("//", StringComparison.Ordinal));
        Assert.DoesNotContain("@import", css, StringComparison.OrdinalIgnoreCase);

        var stylesheetUri = new Uri(client.BaseAddress!, stylesheet);
        foreach (var url in urls)
        {
            using var asset = await client.GetAsync(new Uri(stylesheetUri, url), Ct);
            Assert.True(asset.StatusCode == HttpStatusCode.OK, $"{stylesheet}: {url} → {(int)asset.StatusCode}");
        }
    }

    [GeneratedRegex(@"url\(\s*[""']?(?<url>[^""')]+)[""']?\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex CssUrl();
}
