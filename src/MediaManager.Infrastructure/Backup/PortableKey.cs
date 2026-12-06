using System.Security.Cryptography;
using System.Text.Json;

namespace MediaManager.Infrastructure.Backup;

/// <summary>
/// Taşınabilir anahtar dosyasının biçimi (Risks.md S8, karar T1): Data Protection anahtarlarının çözülmüş XML'i, yedek parolasından
/// PBKDF2-SHA256 ile türetilen 256 bit anahtarla AES-GCM şifrelenir. Dosya tuzu ve tekrar sayısını taşır; parolayla başka makinede çözülür.
/// </summary>
internal static class PortableKey
{
    internal const int Format = 1;
    internal const int Iterations = 600_000;
    internal const int SaltSize = 16;
    internal const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public static byte[] DeriveKey(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, KeySize);

    public static string Encrypt(byte[] key, byte[] salt, int iterations, byte[] plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];
        using (var aes = new AesGcm(key, TagSize))
        {
            aes.Encrypt(nonce, plaintext, ciphertext, tag);
        }

        return JsonSerializer.Serialize(new PortableKeyFile(Format, "PBKDF2-SHA256", iterations, salt, nonce, tag, ciphertext));
    }

    /// <summary>Parola yanlışsa veya dosya bozuksa <see cref="CryptographicException"/> fırlatır.</summary>
    public static byte[] Decrypt(string json, string password)
    {
        var file = JsonSerializer.Deserialize<PortableKeyFile>(json) ?? throw new CryptographicException("Taşınabilir anahtar dosyası okunamadı.");
        if (file.Format != Format || file.Iterations < 1 || file.Nonce.Length != NonceSize || file.Tag.Length != TagSize)
        {
            throw new CryptographicException("Taşınabilir anahtar dosyasının biçimi desteklenmiyor.");
        }

        var key = DeriveKey(password, file.Salt, file.Iterations);
        var plaintext = new byte[file.Ciphertext.Length];
        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(file.Nonce, file.Ciphertext, file.Tag, plaintext);
        return plaintext;
    }

    private sealed record PortableKeyFile(int Format, string Kdf, int Iterations, byte[] Salt, byte[] Nonce, byte[] Tag, byte[] Ciphertext);
}
