using System.Globalization;
using MediaManager.Application.Accounts;

namespace MediaManager.Application.Tests.Accounts;

/// <summary>Yeniden kimlik doğrulama penceresi (Architecture §5.4) ve authenticator kurulum biçimleri (§5.3).</summary>
public sealed class TwoFactorRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, true)]
    [InlineData(9 * 60 + 59, true)]
    [InlineData(10 * 60, false)]
    [InlineData(-30, true)]      // küçük saat farkı
    [InlineData(-5 * 60, false)] // gelecekteki zaman güvenilmez
    public void Authentication_is_recent_for_ten_minutes(int secondsAgo, bool expected) =>
        Assert.Equal(expected, RecentAuthentication.IsRecent(Now.AddSeconds(-secondsAgo).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), Now));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-5")]
    public void Missing_or_malformed_time_is_not_recent(string? claim) =>
        Assert.False(RecentAuthentication.IsRecent(claim, Now));

    [Fact]
    public void Otpauth_uri_escapes_issuer_and_user_name()
    {
        var uri = TwoFactorService.OtpAuthUri("Medya Sunucu", "ayşe", "ABCDEFGHIJKLMNOP");

        Assert.Equal("otpauth://totp/Medya%20Sunucu:ay%C5%9Fe?secret=ABCDEFGHIJKLMNOP&issuer=Medya%20Sunucu&digits=6&period=30", uri);
    }

    [Fact]
    public void Manual_key_is_grouped_in_lowercase()
    {
        // Türkçe kültürde "I".ToLower() "ı" olur; anahtar kültürden bağımsız küçültülmelidir.
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.Equal("abcd efgh ijkl mn", TwoFactorService.FormatKey("ABCDEFGHIJKLMN"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
