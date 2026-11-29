using System.Globalization;
using MediaManager.Web.Localization;

namespace MediaManager.Web.Tests.Localization;

/// <summary>Boyut, süre ve tarih biçimlerinin dile göre gösterimi (P0 §8, İB 4.4).</summary>
public sealed class DisplayFormatTests
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    [Fact]
    public void Size_uses_the_cultures_decimal_separator()
    {
        const long size = 1536L * 1024 * 1024;

        Assert.Equal("1,5 GB", DisplayFormat.Size(size, Turkish));
        Assert.Equal("1,5 GB", DisplayFormat.Size(size, German));
        Assert.Equal("1.5 GB", DisplayFormat.Size(size, English));
    }

    [Theory]
    [InlineData(5L * 1024 * 1024 + 512 * 1024, "5,5 MB")]
    [InlineData(2048, "2 KB")]
    [InlineData(0, "0 KB")]
    public void Size_picks_the_unit(long bytes, string expected) =>
        Assert.Equal(expected, DisplayFormat.Size(bytes, Turkish));

    [Theory]
    [InlineData(245, "4:05")]
    [InlineData(3723, "1:02:03")]
    [InlineData(0, "0:00")]
    public void Duration_has_hours_only_when_needed(int seconds, string expected) =>
        Assert.Equal(expected, DisplayFormat.Duration(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Missing_values_show_a_dash()
    {
        Assert.Equal(DisplayFormat.Missing, DisplayFormat.Duration(null));
        Assert.Equal(DisplayFormat.Missing, DisplayFormat.Date(null));
    }

    [Fact]
    public void Date_is_converted_from_utc_and_follows_the_culture()
    {
        var utc = new DateTime(2026, 11, 29, 17, 20, 0, DateTimeKind.Utc);
        var berlin = TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");

        Assert.StartsWith("29.11.2026 18:20", DisplayFormat.Date(utc, Turkish, berlin), StringComparison.Ordinal);
        Assert.StartsWith("29.11.2026 18:20", DisplayFormat.Date(utc, German, berlin), StringComparison.Ordinal);
        Assert.StartsWith("11/29/2026 6:20", DisplayFormat.Date(utc, English, berlin), StringComparison.Ordinal);
    }

    [Fact]
    public void Date_treats_unspecified_kind_as_utc()
    {
        var unspecified = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);

        Assert.StartsWith("1.01.2026 00:00", DisplayFormat.Date(unspecified, Turkish, TimeZoneInfo.Utc), StringComparison.Ordinal);
    }
}
