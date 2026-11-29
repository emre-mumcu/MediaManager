using MediaManager.Domain.Common;

namespace MediaManager.Domain.Tests.Common;

/// <summary>ADR-0021: Türkçe ve Almanca duyarlı katlama.</summary>
public sealed class TextFoldingTests
{
    [Theory]
    [InlineData("IŞIK")]
    [InlineData("Işık")]
    [InlineData("ışık")]
    [InlineData("isik")]
    [InlineData("İŞİK")]
    public void Turkish_i_variants_and_diacritics_fold_together(string value) =>
        Assert.Equal("isik", TextFolding.Fold(value));

    [Theory]
    [InlineData("Çağrı Ölmez Ünlü", "cagri olmez unlu")]
    [InlineData("Straße", "strasse")]
    [InlineData("Müller", "muller")]
    [InlineData("Crème Brûlée", "creme brulee")]
    [InlineData("  Aile   Fotoğrafları  ", "aile fotograflari")]
    [InlineData("FİLMLER", "filmler")]
    [InlineData("VIDEO", "video")]
    public void Folds_case_diacritics_and_whitespace(string value, string expected) =>
        Assert.Equal(expected, TextFolding.Fold(value));
}
