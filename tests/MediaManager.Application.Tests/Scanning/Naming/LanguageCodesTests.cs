using System.Globalization;
using MediaManager.Application.Scanning.Naming;

namespace MediaManager.Application.Tests.Scanning.Naming;

/// <summary>Dil adı ve kodlarının ISO 639-2/B'ye çevrilmesi (İB 6.2; FFmpeg/Matroska ile aynı biçim).</summary>
public sealed class LanguageCodesTests
{
    [Theory]
    [InlineData("tr", "tur")]
    [InlineData("TUR", "tur")]
    [InlineData("Turkish", "tur")]
    [InlineData("türkçe", "tur")]
    [InlineData("de", "ger")]
    [InlineData("deu", "ger")]
    [InlineData("ger", "ger")]
    [InlineData("Deutsch", "ger")]
    [InlineData("fra", "fre")]
    [InlineData("nl", "dut")]
    [InlineData("pt-BR", "por")]
    [InlineData("zh_TW", "chi")]
    [InlineData("eng", "eng")]
    [InlineData("English", "eng")]
    public void Codes_and_names_map_to_the_bibliographic_code(string value, string expected) =>
        Assert.Equal(expected, LanguageCodes.Normalize(value));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("xyz")]
    [InlineData("1080p")]
    [InlineData("forced")]
    public void Unknown_values_are_not_languages(string? value) => Assert.Null(LanguageCodes.Normalize(value));

    [Fact]
    public void Result_does_not_depend_on_the_current_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            // Türkçe kültürde "I" küçük harfe "ı" olur; eşleştirme kültürden bağımsız olmalıdır.
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.Equal("ita", LanguageCodes.Normalize("IT"));
            Assert.Equal("ind", LanguageCodes.Normalize("ID"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
