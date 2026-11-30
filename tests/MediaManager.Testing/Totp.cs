using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;

namespace MediaManager.Testing;

/// <summary>
/// Testlerde authenticator uygulamasını taklit eder: RFC 6238 TOTP (HMAC-SHA1, 30 sn, 6 hane). Anahtar, kurulum sayfasında
/// gösterilen base32 değerdir (boşluk ve büyük/küçük harf yok sayılır).
/// </summary>
public static class Totp
{
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const int StepSeconds = 30;
    private const int Digits = 6;

    public static string Compute(string base32Key, DateTimeOffset at)
    {
        var key = DecodeBase32(base32Key);
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, at.ToUnixTimeSeconds() / StepSeconds);
        var hash = HMACSHA1.HashData(key, counter);
        var offset = hash[^1] & 0x0F;
        var binary = (BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(offset, 4)) & 0x7FFFFFFF) % 1_000_000;
        return binary.ToString(CultureInfo.InvariantCulture).PadLeft(Digits, '0');
    }

    private static byte[] DecodeBase32(string value)
    {
        var bits = 0;
        var buffer = 0;
        var output = new List<byte>();
        foreach (var c in value.Where(c => !char.IsWhiteSpace(c) && c != '=').Select(char.ToUpperInvariant))
        {
            var index = Base32Alphabet.IndexOf(c, StringComparison.Ordinal);
            if (index < 0)
            {
                throw new FormatException($"Geçersiz base32 karakteri: {c}");
            }

            buffer = (buffer << 5) | index;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                output.Add((byte)(buffer >> bits));
                buffer &= (1 << bits) - 1;
            }
        }

        return [.. output];
    }
}
