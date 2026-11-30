using System.Text.RegularExpressions;
using MediaManager.Application.Users;

namespace MediaManager.Application.Tests.Users;

/// <summary>Davet kodu ve geçici parola üretimi (Architecture §5.6).</summary>
public sealed partial class SecretCodesTests
{
    [Fact]
    public void Invitation_code_is_twelve_base32_characters_in_groups()
    {
        var code = SecretCodes.NewInvitationCode();

        Assert.Matches(InvitationCode(), code);
        Assert.NotEqual(code, SecretCodes.NewInvitationCode());
    }

    [Fact]
    public void Hash_ignores_case_dashes_and_spaces()
    {
        var hash = SecretCodes.HashInvitationCode("ABCD-EFGH-JKLM");

        Assert.Equal(64, hash.Length);
        Assert.Equal(hash, SecretCodes.HashInvitationCode(" abcd efgh-jklm "));
        Assert.Equal(hash, SecretCodes.HashInvitationCode("abcdefghjklm"));
        Assert.NotEqual(hash, SecretCodes.HashInvitationCode("ABCD-EFGH-JKLN"));
    }

    [Fact]
    public void Hash_is_independent_of_the_current_culture()
    {
        // Türkçe kültürde "i".ToUpper() "İ" olur; kod karşılaştırması kültürden bağımsız olmalıdır.
        var invariant = SecretCodes.HashInvitationCode("ABCD-EFGH-IJKL");
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
            Assert.Equal(invariant, SecretCodes.HashInvitationCode("abcd-efgh-ijkl"));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Temporary_password_is_long_and_avoids_confusable_characters()
    {
        var password = SecretCodes.NewTemporaryPassword();

        Assert.Equal(SecretCodes.TemporaryPasswordLength, password.Length);
        Assert.DoesNotMatch("[0Oo1lI]", password);
        Assert.NotEqual(password, SecretCodes.NewTemporaryPassword());
    }

    [GeneratedRegex("^[A-Z2-7]{4}-[A-Z2-7]{4}-[A-Z2-7]{4}$")]
    private static partial Regex InvitationCode();
}
