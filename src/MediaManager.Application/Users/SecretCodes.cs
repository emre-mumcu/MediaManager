using System.Security.Cryptography;
using System.Text;

namespace MediaManager.Application.Users;

/// <summary>
/// Davet kodları ve geçici parolalar (Architecture §5.6). Değerler <see cref="RandomNumberGenerator"/> ile üretilir;
/// davet kodunun yalnızca SHA-256 özeti saklanır.
/// </summary>
public static class SecretCodes
{
    /// <summary>Davet kodu uzunluğu (base32, gruplama tireleri hariç).</summary>
    public const int InvitationCodeLength = 12;

    /// <summary>Geçici parola uzunluğu.</summary>
    public const int TemporaryPasswordLength = 16;

    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>Karıştırılabilen karakterler (0/O/o, 1/l/I) çıkarılmıştır: parola elle okunup yazılır.</summary>
    private const string PasswordAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";

    private const int GroupLength = 4;

    /// <summary>Yeni davet kodu, okunabilir biçimde (ör. <c>ABCD-EFGH-JKLM</c>).</summary>
    public static string NewInvitationCode()
    {
        var code = RandomNumberGenerator.GetString(Base32Alphabet, InvitationCodeLength);
        return string.Join('-', Enumerable.Range(0, InvitationCodeLength / GroupLength).Select(i => code.Substring(i * GroupLength, GroupLength)));
    }

    /// <summary>
    /// Kodun özeti. Tireler ve boşluklar yok sayılır, harfler büyütülür (kullanıcı kodu küçük harfle veya gruplamadan yazabilir).
    /// </summary>
    public static string HashInvitationCode(string code)
    {
        var normalized = new string(code.Where(c => c != '-' && !char.IsWhiteSpace(c)).Select(char.ToUpperInvariant).ToArray());
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }

    public static string NewTemporaryPassword() => RandomNumberGenerator.GetString(PasswordAlphabet, TemporaryPasswordLength);
}
