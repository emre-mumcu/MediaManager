using System.Text.RegularExpressions;
using MediaManager.Testing;

namespace MediaManager.Web.Tests.Architecture;

/// <summary>
/// Frontend kurallarının kaynak kodda korunduğunu doğrular (CLAUDE.md §6, ADR-0028):
/// tek merkezi Sass tema katmanı, bileşen/sayfa CSS'i yok, inline stil bloğu yok,
/// <c>style</c> attribute'u yalnızca çalışma zamanı CSS custom property'leri için, harici kaynak yok (ADR-0003).
/// </summary>
public sealed partial class FrontendRulesTests
{
    private static readonly string WebRoot = Path.Combine(RepositoryRoot.Path, "src", "MediaManager.Web");

    [Fact]
    public void Css_files_exist_only_in_vendor_libraries_and_the_compiled_theme()
    {
        var allowed = new[]
        {
            Path.Combine(WebRoot, "wwwroot", "lib") + Path.DirectorySeparatorChar,
            Path.Combine(WebRoot, "wwwroot", "css", "app.css"),
        };

        var violations = SourceFiles("*.css")
            .Where(file => !allowed.Any(prefix => file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            .Select(Relative)
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Sass_sources_live_only_in_the_styles_folder()
    {
        var stylesRoot = Path.Combine(WebRoot, "Styles") + Path.DirectorySeparatorChar;

        var violations = SourceFiles("*.scss")
            .Concat(SourceFiles("*.sass"))
            .Where(file => !file.StartsWith(stylesRoot, StringComparison.OrdinalIgnoreCase))
            .Select(Relative)
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Markup_has_no_style_blocks()
    {
        var violations = MarkupFiles()
            .Where(file => StyleBlock().IsMatch(File.ReadAllText(file)))
            .Select(Relative)
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Style_attributes_only_set_custom_properties()
    {
        var violations = new List<string>();

        foreach (var file in MarkupFiles())
        {
            foreach (Match match in StyleAttribute().Matches(File.ReadAllText(file)))
            {
                var declarations = match.Groups["value"].Value
                    .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                if (declarations.Length == 0
                    || declarations.Any(d => !d.StartsWith("--mm-", StringComparison.Ordinal)))
                {
                    violations.Add($"{Relative(file)}: {match.Value}");
                }
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void Markup_and_styles_reference_no_external_resources()
    {
        var files = MarkupFiles().Concat(Directory.EnumerateFiles(
            Path.Combine(WebRoot, "Styles"), "*.scss", SearchOption.AllDirectories)
            .Where(file => !IsVendor(file)));

        var violations = files
            .Where(file => ExternalReference().IsMatch(File.ReadAllText(file)))
            .Select(Relative)
            .ToList();

        Assert.Empty(violations);
    }

    private static IEnumerable<string> MarkupFiles() =>
        SourceFiles("*.razor").Concat(SourceFiles("*.html")).Concat(SourceFiles("*.cshtml"));

    private static IEnumerable<string> SourceFiles(string pattern) =>
        Directory.EnumerateFiles(WebRoot, pattern, SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(file));

    private static bool IsBuildOutput(string file)
    {
        var relative = Path.GetRelativePath(WebRoot, file);
        return relative.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || relative.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsVendor(string file) =>
        Path.GetRelativePath(WebRoot, file)
            .StartsWith(Path.Combine("Styles", "vendor") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static string Relative(string file) => Path.GetRelativePath(WebRoot, file);

    [GeneratedRegex(@"<style[\s>]", RegexOptions.IgnoreCase)]
    private static partial Regex StyleBlock();

    [GeneratedRegex(@"\sstyle\s*=\s*""(?<value>[^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex StyleAttribute();

    // src/href/url()/@import ile http(s) veya protokolden bağımsız (//) adres
    [GeneratedRegex(@"(?:src|href)\s*=\s*[""']?\s*(?:https?:)?//|url\(\s*[""']?\s*(?:https?:)?//|@import\s+[""']?\s*(?:url\()?\s*[""']?(?:https?:)?//", RegexOptions.IgnoreCase)]
    private static partial Regex ExternalReference();
}
