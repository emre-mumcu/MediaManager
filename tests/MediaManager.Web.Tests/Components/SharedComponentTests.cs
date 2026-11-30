using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using MediaManager.Domain.Libraries;
using MediaManager.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MediaManager.Web.Tests.Components;

/// <summary>
/// Ortak bileşenlerin çıktısı (İB 4.5). Bileşenler ASP.NET Core'un yerleşik <see cref="HtmlRenderer"/>'ı ile
/// sunucusuz çizilir; ek test paketi gerekmez.
/// </summary>
public sealed class SharedComponentTests
{
    [Theory]
    [InlineData(42.5, "42")]
    [InlineData(61.6, "62")]
    [InlineData(150, "100")]
    [InlineData(-3, "0")]
    [InlineData(double.NaN, "0")]
    public async Task Progress_bar_uses_a_fill_class_without_inline_style_and_clamps(double percent, string expected)
    {
        // Doluluk %1'lik tema sınıfıyla verilir; style özniteliği yok (CSP yalnızca self, İB 5.8).
        var html = await RenderAsync<ProgressBar>(new() { [nameof(ProgressBar.Percent)] = percent }, "tr-TR");

        Assert.Contains($"mm-fill-{expected} ", html, StringComparison.Ordinal);
        Assert.DoesNotContain("style=", html, StringComparison.Ordinal);
        Assert.Contains($"aria-valuenow=\"{expected}\"", html, StringComparison.Ordinal);
        Assert.Contains("role=\"progressbar\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"İzlenen\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"mm-progress", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Inline_progress_bar_uses_the_resume_bar_class_and_custom_label()
    {
        var html = await RenderAsync<ProgressBar>(new()
        {
            [nameof(ProgressBar.Percent)] = 10d,
            [nameof(ProgressBar.Variant)] = ProgressBarVariant.Inline,
            [nameof(ProgressBar.Label)] = "Tarama",
        });

        Assert.Contains("class=\"mm-resume-bar", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Tarama\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Media_tile_renders_shape_image_progress_and_play_overlay()
    {
        var html = await RenderAsync<MediaTile>(new()
        {
            [nameof(MediaTile.Href)] = "items/1",
            [nameof(MediaTile.Title)] = "Babam ve Oğlum",
            [nameof(MediaTile.Meta)] = "2005",
            [nameof(MediaTile.Shape)] = CardShape.Thumb,
            [nameof(MediaTile.ImageUrl)] = "api/img/1/thumb?v=2",
            [nameof(MediaTile.ProgressPercent)] = (double?)61,
            [nameof(MediaTile.ShowPlayOverlay)] = true,
        });

        Assert.Contains("<a class=\"mm-thumb\" href=\"items/1\">", html, StringComparison.Ordinal);
        Assert.Matches("<img src=\"api/img/1/thumb[?]v=2\" alt(=\"\")? loading=\"lazy\" decoding=\"async\"", html);
        Assert.Contains("mm-play-overlay", html, StringComparison.Ordinal);
        Assert.Contains("mm-fill-61 ", html, StringComparison.Ordinal);
        Assert.Contains("Babam ve Oğlum", html, StringComparison.Ordinal);
        Assert.DoesNotContain("mm-offline", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Offline_tile_is_greyed_with_badge_and_no_play_overlay()
    {
        var html = await RenderAsync<MediaTile>(new()
        {
            [nameof(MediaTile.Href)] = "items/1",
            [nameof(MediaTile.Title)] = "USB'deki film",
            [nameof(MediaTile.IsOffline)] = true,
            [nameof(MediaTile.ShowPlayOverlay)] = true,
        }, "en-US");

        Assert.Contains("class=\"mm-poster mm-offline\"", html, StringComparison.Ordinal);
        Assert.Contains("mm-offline-badge", html, StringComparison.Ordinal);
        Assert.Contains("Offline", html, StringComparison.Ordinal);
        Assert.DoesNotContain("mm-play-overlay", html, StringComparison.Ordinal);
        Assert.Contains("mm-art-fallback", html, StringComparison.Ordinal);
        Assert.Contains("bi-film", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<img", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tile_title_is_html_encoded()
    {
        var html = await RenderAsync<MediaTile>(new()
        {
            [nameof(MediaTile.Href)] = "items/1",
            [nameof(MediaTile.Title)] = "<script>alert(1)</script>",
        });

        Assert.DoesNotContain("<script>", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "<h1 class=\"h4 mb-2\">Boş</h1>")]
    [InlineData(2, "<h2 class=\"h5 mb-2\">Boş</h2>")]
    public async Task Empty_state_heading_level_is_configurable(int level, string expected)
    {
        var html = await RenderAsync<EmptyState>(new()
        {
            [nameof(EmptyState.Title)] = "Boş",
            [nameof(EmptyState.Description)] = "Açıklama",
            [nameof(EmptyState.HeadingLevel)] = level,
        });

        Assert.Contains(expected, html, StringComparison.Ordinal);
        Assert.Contains("Açıklama", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ToastVariant.Success, "text-bg-success", "bi-check-circle")]
    [InlineData(ToastVariant.Info, "text-bg-dark", "bi-info-circle")]
    public async Task Toast_is_a_polite_live_region_with_close_button(ToastVariant variant, string css, string icon)
    {
        var html = await RenderAsync<Toast>(new()
        {
            [nameof(Toast.Message)] = "Tarama kuyruğa alındı.",
            [nameof(Toast.Variant)] = variant,
        }, "de-DE");

        Assert.Contains(css, html, StringComparison.Ordinal);
        Assert.Contains(icon, html, StringComparison.Ordinal);
        Assert.Contains("role=\"status\" aria-live=\"polite\"", html, StringComparison.Ordinal);
        Assert.Contains("data-bs-dismiss=\"toast\" aria-label=\"Schließen\"", html, StringComparison.Ordinal);
        Assert.Contains("data-mm-autohide", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(LibraryKind.Movies, CardShape.Poster, "mm-poster", "posters")]
    [InlineData(LibraryKind.TvShows, CardShape.Poster, "mm-poster", "posters")]
    [InlineData(LibraryKind.Videos, CardShape.Thumb, "mm-thumb", "thumbs")]
    [InlineData(LibraryKind.Photos, CardShape.Square, "mm-square", "squares")]
    public void Card_shape_follows_the_library_kind(LibraryKind kind, CardShape shape, string cardClass, string layoutClass)
    {
        Assert.Equal(shape, CardShapes.For(kind));
        Assert.Equal(cardClass, CardShapes.CardClass(shape));
        Assert.Equal(layoutClass, CardShapes.LayoutClass(shape));
    }

    private static async Task<string> RenderAsync<TComponent>(Dictionary<string, object?> parameters, string culture = "tr-TR")
        where TComponent : IComponent
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddLocalization()
            .AddWebEncoders(options => options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All)) // uygulamayla aynı (Program.cs)
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            try
            {
                var output = await renderer.RenderComponentAsync<TComponent>(ParameterView.FromDictionary(parameters));
                return output.ToHtmlString();
            }
            finally
            {
                (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
            }
        });
    }
}
