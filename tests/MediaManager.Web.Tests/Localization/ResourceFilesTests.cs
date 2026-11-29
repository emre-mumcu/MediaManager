using System.Globalization;
using System.Xml.Linq;
using MediaManager.Testing;
using MediaManager.Web.Localization;
using MediaManager.Web.Resources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace MediaManager.Web.Tests.Localization;

/// <summary>
/// Kaynak dosyalarının bütünlüğü (ADR-0029): her Türkçe (nötr) <c>.resx</c> için desteklenen her dilde
/// aynı anahtarlara sahip, boş değeri olmayan bir çeviri dosyası bulunur.
/// </summary>
public sealed partial class ResourceFilesTests
{
    private static readonly string ResourcesRoot = Path.Combine(RepositoryRoot.Path, "src", "MediaManager.Web", "Resources");

    /// <summary>Nötr dil (Türkçe) dışındaki diller: dosya soneki olarak kullanılır.</summary>
    private static readonly string[] TranslatedLanguages = AppCultures.Supported
        .Skip(1)
        .Select(culture => culture.TwoLetterISOLanguageName)
        .ToArray();

    public static TheoryData<string> NeutralResourceFiles()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(ResourcesRoot, "*.resx", SearchOption.AllDirectories)
            .Where(file => !Path.GetFileNameWithoutExtension(file).Contains('.', StringComparison.Ordinal)))
        {
            data.Add(Path.GetRelativePath(ResourcesRoot, file));
        }

        return data;
    }

    [Fact]
    public void Default_culture_is_turkish_and_neutral_resources_are_turkish()
    {
        Assert.Equal("tr-TR", AppCultures.Default.Name);
        Assert.Equal(["tr", "en", "de"], AppCultures.Supported.Select(culture => culture.TwoLetterISOLanguageName));
    }

    [Theory]
    [MemberData(nameof(NeutralResourceFiles))]
    public void Every_resource_file_is_translated_with_the_same_keys(string neutralFile)
    {
        var neutralPath = Path.Combine(ResourcesRoot, neutralFile);
        var neutral = Entries(neutralPath);
        Assert.NotEmpty(neutral);
        Assert.All(neutral, entry => Assert.False(string.IsNullOrWhiteSpace(entry.Value), $"{neutralFile}: {entry.Key} boş"));

        foreach (var language in TranslatedLanguages)
        {
            var translatedPath = Path.ChangeExtension(neutralPath, $".{language}.resx");
            Assert.True(File.Exists(translatedPath), $"{neutralFile}: {language} çevirisi yok");

            var translated = Entries(translatedPath);
            Assert.Equal(neutral.Keys.Order(StringComparer.Ordinal), translated.Keys.Order(StringComparer.Ordinal));
            Assert.All(translated, entry => Assert.False(string.IsNullOrWhiteSpace(entry.Value), $"{language}: {entry.Key} boş"));
        }
    }

    [Fact]
    public void Translation_files_have_a_neutral_counterpart()
    {
        var orphans = Directory.EnumerateFiles(ResourcesRoot, "*.resx", SearchOption.AllDirectories)
            .Select(file => (File: file, Name: Path.GetFileNameWithoutExtension(file)))
            .Where(entry => entry.Name.Contains('.', StringComparison.Ordinal))
            .Where(entry => !File.Exists(Path.Combine(
                Path.GetDirectoryName(entry.File)!,
                Path.GetFileNameWithoutExtension(entry.Name) + ".resx")))
            .Select(entry => Path.GetRelativePath(ResourcesRoot, entry.File))
            .ToList();

        Assert.Empty(orphans);
    }

    [Theory]
    [InlineData("tr-TR", "Dil seçin")]
    [InlineData("en-US", "Choose language")]
    [InlineData("de-DE", "Sprache wählen")]
    public void Localizer_reads_compiled_resources_for_each_culture(string culture, string expected)
    {
        using var services = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider();
        var localizer = services.GetRequiredService<IStringLocalizer<UiText>>();
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);

            var text = localizer["LanguagePicker.Label"];

            Assert.False(text.ResourceNotFound);
            Assert.Equal(expected, text.Value);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// Koda gömülü kullanıcı metni yok (CLAUDE.md §4, Roadmap Phase 4 kabul kriteri): Razor işaretlemesinde, yorumlar
    /// dışında Türkçeye özgü harf geçmez. Sezgisel bir korumadır; metinler kaynak dosyalarından gelir.
    /// </summary>
    [Fact]
    public void Razor_markup_has_no_hardcoded_turkish_text()
    {
        var componentsRoot = Path.Combine(RepositoryRoot.Path, "src", "MediaManager.Web", "Components");
        var violations = new List<string>();

        foreach (var file in Directory.EnumerateFiles(componentsRoot, "*.razor", SearchOption.AllDirectories))
        {
            var markup = RazorComment().Replace(File.ReadAllText(file), string.Empty);
            markup = LineComment().Replace(markup, string.Empty);
            violations.AddRange(TurkishText().Matches(markup)
                .Select(match => $"{Path.GetRelativePath(componentsRoot, file)}: {match.Value.Trim()}"));
        }

        Assert.Empty(violations);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"@\*.*?\*@", System.Text.RegularExpressions.RegexOptions.Singleline)]
    private static partial System.Text.RegularExpressions.Regex RazorComment();

    [System.Text.RegularExpressions.GeneratedRegex(@"//[^\r\n]*")]
    private static partial System.Text.RegularExpressions.Regex LineComment();

    [System.Text.RegularExpressions.GeneratedRegex(@"[^\r\n]*[çğıöşüÇĞİÖŞÜ][^\r\n]*")]
    private static partial System.Text.RegularExpressions.Regex TurkishText();

    private static Dictionary<string, string> Entries(string path) =>
        XDocument.Load(path).Root!
            .Elements("data")
            .ToDictionary(
                data => (string)data.Attribute("name")!,
                data => (string?)data.Element("value") ?? string.Empty,
                StringComparer.Ordinal);
}
