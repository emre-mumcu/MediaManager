using System.Net;
using System.Text.RegularExpressions;
using MediaManager.Domain.Media;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>
/// WCAG 2.2 AA otomatik işaretleme denetimi (İB 11.3, docs/Accessibility.md). Bütün sayfalar örnek veriyle çizilir ve şu kurallar
/// denetlenir: sayfa dili (3.1.1), boş olmayan başlık (2.4.2), tek <c>h1</c> ve atlanmayan başlık düzeyi (1.3.1), içeriğe atla
/// bağlantısı ve <c>main</c> bölgesi (2.4.1), görsellerde <c>alt</c> (1.1.1), etiketli form alanları (1.3.1, 4.1.2), adı olan
/// düğme ve bağlantılar (2.4.4, 4.1.2), pozitif <c>tabindex</c> yok (2.4.3), tekil <c>id</c> (4.1.1) ve geçerli <c>aria-labelledby</c>.
/// Renk karşıtlığı, odak görünürlüğü ve klavye akışı elle denetlenir (aynı belge).
/// </summary>
public sealed partial class AccessibilityAuditTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_page_passes_the_markup_checks()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        Guid movie, series, photo, person, library, user;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            var seed = await ScaleSeed.SeedAsync(db, new ScaleSeedOptions { Movies = 6, Series = 1, SeasonsPerSeries = 1, EpisodesPerSeason = 2, Photos = 3, People = 5 }, Ct);
            library = seed.MoviesLibraryId;
            movie = await db.MediaItems.Where(item => item.Kind == MediaItemKind.Movie).Select(item => item.Id).FirstAsync(Ct);
            series = await db.MediaItems.Where(item => item.Kind == MediaItemKind.Series).Select(item => item.Id).FirstAsync(Ct);
            photo = await db.MediaItems.Where(item => item.Kind == MediaItemKind.Photo).Select(item => item.Id).FirstAsync(Ct);
            person = await db.People.Select(p => p.Id).FirstAsync(Ct);
        }

        user = await factory.CreateUserAsync("ayse", MediaManager.Application.Users.AppRoles.User);

        string[] pages =
        [
            "/", "/libraries", $"/libraries/{library}", "/libraries/unmatched", "/search?q=Gece", "/search",
            $"/items/{movie}", $"/items/{movie}/edit", $"/items/{movie}/artwork", $"/series/{series}", $"/people/{person}",
            $"/photos/{photo}", $"/photos/{photo}/albums", $"/play/{movie}", "/collections", "/favorites", "/watchlist", "/history",
            "/notifications", "/account/password", "/account/sessions", "/account/two-factor",
            "/admin", "/admin/users", "/admin/users/new", $"/admin/users/{user}", "/admin/invitations", "/admin/jobs", "/admin/streams",
            "/admin/settings", "/admin/server", "/admin/audit", "/admin/backup", "/admin/storage", "/error/404",
        ];

        var violations = new List<string>();
        foreach (var page in pages)
        {
            using var response = await client.GetAsync(page, Ct);
            Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound, $"{page}: {response.StatusCode}");
            violations.AddRange(Audit(await response.Content.ReadAsStringAsync(Ct)).Select(problem => $"{page}: {problem}"));
        }

        using var anonymous = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        foreach (var page in new[] { "/account/login" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, page);
            request.Headers.Add(MediaManagerWebFactory.AnonymousHeader, "1");
            using var response = await anonymous.SendAsync(request, Ct);
            violations.AddRange(Audit(await response.Content.ReadAsStringAsync(Ct)).Select(problem => $"{page}: {problem}"));
        }

        Assert.Empty(violations);
    }

    /// <summary>Kuralların kendisi: bilinen hatalı işaretleme yakalanır.</summary>
    [Fact]
    public void The_audit_detects_known_problems()
    {
        const string bad = """
            <html><head><title> </title></head><body><nav></nav>
            <h1>A</h1><h1>B</h1><h4>atlanan</h4>
            <img src="a.webp"><input id="x" type="text"><input id="x" type="checkbox">
            <button class="btn"><i class="bi bi-x"></i></button><a href="/y"></a><div tabindex="2"></div>
            <section aria-labelledby="yok"></section>
            </body></html>
            """;

        var problems = Audit(bad);

        foreach (var expected in new[] { "lang", "title", "h1", "heading", "skip", "main", "img", "label", "id", "button", "link", "tabindex", "aria-labelledby" })
        {
            Assert.Contains(problems, problem => problem.StartsWith(expected, StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// Renk karşıtlığı (1.4.3, 1.4.11): tema belirteçlerinden (<c>Styles/_tokens.scss</c>) hesaplanır. Metin çiftleri en az 4,5:1,
    /// odak halkası ve sınır dışı arayüz öğeleri en az 3:1 olmalıdır.
    /// </summary>
    [Theory]
    [InlineData("mm-dark-text", "mm-dark-bg", 4.5)]
    [InlineData("mm-dark-text", "mm-dark-surface-2", 4.5)]
    [InlineData("mm-dark-muted", "mm-dark-bg", 4.5)]
    [InlineData("mm-dark-muted", "mm-dark-surface", 4.5)]
    [InlineData("mm-dark-muted", "mm-dark-surface-2", 4.5)]
    [InlineData("mm-dark-accent", "mm-dark-bg", 4.5)]
    [InlineData("mm-dark-accent-ink", "mm-dark-accent", 4.5)]
    [InlineData("mm-dark-accent-ink", "mm-dark-accent-hover", 4.5)]
    [InlineData("mm-dark-focus", "mm-dark-bg", 4.5)]
    [InlineData("mm-dark-focus", "mm-dark-surface-2", 3)]
    [InlineData("mm-light-text", "mm-light-bg", 4.5)]
    [InlineData("mm-light-text", "mm-light-surface-2", 4.5)]
    [InlineData("mm-light-muted", "mm-light-bg", 4.5)]
    [InlineData("mm-light-muted", "mm-light-surface", 4.5)]
    [InlineData("mm-light-muted", "mm-light-surface-2", 4.5)]
    [InlineData("mm-light-accent-text", "mm-light-bg", 4.5)]
    [InlineData("mm-light-accent-ink", "mm-light-accent", 4.5)]
    [InlineData("mm-light-accent-ink", "mm-light-accent-hover", 4.5)]
    [InlineData("mm-light-focus", "mm-light-bg", 4.5)]
    [InlineData("mm-light-focus", "mm-light-surface", 3)]
    [InlineData("mm-success", "mm-dark-bg", 4.5)]
    [InlineData("mm-danger", "mm-dark-bg", 4.5)]
    public void Theme_colors_meet_the_contrast_ratio(string foreground, string background, double minimum)
    {
        var tokens = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "MediaManager.Web", "Styles", "_tokens.scss"));

        var ratio = Contrast(Color(tokens, foreground), Color(tokens, background));

        Assert.True(ratio >= minimum, $"{foreground} / {background}: {ratio:0.00}:1 < {minimum}:1");
    }

    private static string Color(string tokens, string name) =>
        Regex.Match(tokens, $@"\${Regex.Escape(name)}:\s*(#[0-9a-fA-F]{{6}})\s*;") is { Success: true } match
            ? match.Groups[1].Value
            : throw new InvalidOperationException($"${name} bulunamadı");

    private static double Contrast(string first, string second)
    {
        var (a, b) = (Luminance(first), Luminance(second));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(string hex)
    {
        double Channel(int offset)
        {
            var value = Convert.ToInt32(hex.Substring(offset, 2), 16) / 255.0;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(1)) + (0.7152 * Channel(3)) + (0.0722 * Channel(5));
    }

    private static List<string> Audit(string html)
    {
        var problems = new List<string>();
        var body = ScriptOrStyle().Replace(html, string.Empty);

        if (!HtmlLang().IsMatch(body))
        {
            problems.Add("lang: <html> has no lang");
        }

        if (Title().Match(body) is not { Success: true } title || string.IsNullOrWhiteSpace(WebUtility.HtmlDecode(title.Groups[1].Value)))
        {
            problems.Add("title: empty or missing <title>");
        }

        var headings = Heading().Matches(body).Select(match => match.Groups[1].Value[0] - '0').ToList();
        if (headings.Count(level => level == 1) != 1)
        {
            problems.Add($"h1: {headings.Count(level => level == 1)} <h1> elements");
        }

        for (var i = 1; i < headings.Count; i++)
        {
            if (headings[i] > headings[i - 1] + 1)
            {
                problems.Add($"heading: h{headings[i - 1]} → h{headings[i]}");
            }
        }

        // 2.4.1 yalnızca tekrarlanan blok (gezinme) olan sayfalar için: oynatıcı ve giriş sayfasının gezinme menüsü yok.
        if (body.Contains("<nav", StringComparison.Ordinal) && !body.Contains("#main-content\"", StringComparison.Ordinal))
        {
            problems.Add("skip: no skip-to-content link");
        }

        if (!MainLandmark().IsMatch(body))
        {
            problems.Add("main: no <main> landmark");
        }

        problems.AddRange(Tag("img").Matches(body).Where(match => Attribute(match.Value, "alt") is null).Select(match => $"img: {Short(match.Value)}"));

        var ids = Id().Matches(body).Select(match => match.Groups[1].Value).ToList();
        problems.AddRange(ids.GroupBy(id => id, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => $"id: duplicate '{group.Key}'"));

        var labelled = LabelFor().Matches(body).Select(match => match.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        foreach (Match field in FormField().Matches(body))
        {
            var tag = field.Value;
            var type = Attribute(tag, "type") ?? "text";
            if (type is "hidden" or "submit" or "button" or "reset" or "image")
            {
                continue;
            }

            var named = Attribute(tag, "aria-label") is not null || Attribute(tag, "aria-labelledby") is not null || Attribute(tag, "title") is not null
                || (Attribute(tag, "id") is { } id && labelled.Contains(id)) || InsideLabel(body, field.Index);
            if (!named)
            {
                problems.Add($"label: {Short(tag)}");
            }
        }

        foreach (Match button in Button().Matches(body))
        {
            if (!HasName(button.Groups[1].Value, button.Groups[2].Value))
            {
                problems.Add($"button: {Short(button.Value)}");
            }
        }

        foreach (Match link in Link().Matches(body))
        {
            if (!HasName(link.Groups[1].Value, link.Groups[2].Value))
            {
                problems.Add($"link: {Short(link.Value)}");
            }
        }

        problems.AddRange(PositiveTabIndex().Matches(body).Select(match => $"tabindex: {Short(match.Value)}"));

        var idSet = ids.ToHashSet(StringComparer.Ordinal);
        foreach (Match reference in LabelledBy().Matches(body))
        {
            problems.AddRange(reference.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(id => !idSet.Contains(id)).Select(id => $"aria-labelledby: missing '{id}'"));
        }

        return problems;
    }

    /// <summary>Öğe görünür metin, <c>aria-label</c>, <c>aria-labelledby</c>, <c>title</c> veya alt metinli bir görselle adlandırılmış mı.</summary>
    private static bool HasName(string attributes, string content) =>
        Attribute(attributes, "aria-label") is { Length: > 0 } || Attribute(attributes, "aria-labelledby") is not null || Attribute(attributes, "title") is { Length: > 0 }
        || !string.IsNullOrWhiteSpace(WebUtility.HtmlDecode(AnyTag().Replace(content, " ")))
        || Tag("img").Matches(content).Any(img => Attribute(img.Value, "alt") is { Length: > 0 })
        || AnyTag().Matches(content).Any(inner => Attribute(inner.Value, "aria-label") is { Length: > 0 });

    private static bool InsideLabel(string body, int index)
    {
        var open = body.LastIndexOf("<label", index, StringComparison.Ordinal);
        return open >= 0 && body.IndexOf("</label>", open, StringComparison.Ordinal) > index;
    }

    private static string? Attribute(string tag, string name) =>
        Regex.Match(tag, $"""\s{Regex.Escape(name)}(?:="([^"]*)"|(?=[\s>/]))""", RegexOptions.IgnoreCase) is { Success: true } match ? match.Groups[1].Value : null;

    private static Regex Tag(string name) => new($"<{name}\\b[^>]*>", RegexOptions.IgnoreCase);

    private static string Short(string value) => value.Length > 120 ? value[..120] : value;

    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ScriptOrStyle();

    [GeneratedRegex(@"<html\b[^>]*\slang=""[a-z]{2}", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlLang();

    [GeneratedRegex(@"<title>(.*?)</title>", RegexOptions.Singleline)]
    private static partial Regex Title();

    [GeneratedRegex(@"<h([1-6])\b")]
    private static partial Regex Heading();

    [GeneratedRegex(@"<main\b")]
    private static partial Regex MainLandmark();

    [GeneratedRegex(@"\sid=""([^""]+)""")]
    private static partial Regex Id();

    [GeneratedRegex(@"<label\b[^>]*\sfor=""([^""]+)""")]
    private static partial Regex LabelFor();

    [GeneratedRegex(@"<(?:input|select|textarea)\b[^>]*>")]
    private static partial Regex FormField();

    [GeneratedRegex(@"<button\b([^>]*)>(.*?)</button>", RegexOptions.Singleline)]
    private static partial Regex Button();

    [GeneratedRegex(@"<a\b([^>]*\shref=[^>]*)>(.*?)</a>", RegexOptions.Singleline)]
    private static partial Regex Link();

    [GeneratedRegex(@"<[^>]*\stabindex=""[1-9][0-9]*""[^>]*>")]
    private static partial Regex PositiveTabIndex();

    [GeneratedRegex(@"\saria-labelledby=""([^""]+)""")]
    private static partial Regex LabelledBy();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex AnyTag();
}
