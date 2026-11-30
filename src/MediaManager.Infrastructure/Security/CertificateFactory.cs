using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace MediaManager.Infrastructure.Security;

/// <summary>
/// Yerel kök sertifika (CA) ve onunla imzalı sunucu sertifikası üretimi (ADR-0025 güncellemesi, İB 5.8). Harici araç
/// kullanılmaz; .NET <see cref="CertificateRequest"/> API'si yeterlidir. Saf fonksiyonlardır; saklama
/// <see cref="ServerCertificates"/>'tadır.
/// </summary>
internal static class CertificateFactory
{
    public const int KeySize = 3072;
    public static readonly TimeSpan AuthorityLifetime = TimeSpan.FromDays(3650);

    /// <summary>iOS 825 günden uzun geçerli TLS sunucu sertifikalarına güvenmez.</summary>
    public static readonly TimeSpan ServerLifetime = TimeSpan.FromDays(800);

    /// <summary>Süresinin bitmesine bu kadar kala sunucu sertifikası yenilenir.</summary>
    public static readonly TimeSpan RenewalMargin = TimeSpan.FromDays(30);

    /// <summary>Saat farklarına karşı geçerlilik başlangıcı biraz geriye alınır.</summary>
    private static readonly TimeSpan ClockSkew = TimeSpan.FromDays(1);

    private const string ServerAuthenticationOid = "1.3.6.1.5.5.7.3.1";

    public static X509Certificate2 CreateAuthority(string commonName, DateTimeOffset now)
    {
        using var key = RSA.Create(KeySize);
        var request = new CertificateRequest(new X500DistinguishedName($"CN={Escape(commonName)}"), key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: true, pathLengthConstraint: 0, critical: true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, critical: true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, critical: false));
        return request.CreateSelfSigned(now - ClockSkew, now + AuthorityLifetime);
    }

    public static X509Certificate2 CreateServer(
        X509Certificate2 authority,
        string commonName,
        IReadOnlyCollection<string> dnsNames,
        IReadOnlyCollection<IPAddress> addresses,
        DateTimeOffset now)
    {
        using var key = RSA.Create(KeySize);
        var request = new CertificateRequest(new X500DistinguishedName($"CN={Escape(commonName)}"), key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: false, hasPathLengthConstraint: false, pathLengthConstraint: 0, critical: true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(ServerAuthenticationOid)], critical: false));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, critical: false));
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(authority, includeKeyIdentifier: true, includeIssuerAndSerial: false));

        var names = new SubjectAlternativeNameBuilder();
        foreach (var dns in dnsNames)
        {
            names.AddDnsName(dns);
        }

        foreach (var address in addresses)
        {
            names.AddIpAddress(address);
        }

        request.CertificateExtensions.Add(names.Build());

        var notAfter = now + ServerLifetime;
        if (notAfter > authority.NotAfter)
        {
            notAfter = authority.NotAfter;
        }

        var serial = RandomNumberGenerator.GetBytes(16);
        serial[0] &= 0x7F; // pozitif seri numarası
        using var signed = request.Create(authority, now - ClockSkew, notAfter, serial);
        return signed.CopyWithPrivateKey(key);
    }

    /// <summary>
    /// Sunucu sertifikası yenilenmeli mi: süresi bitmek üzere, bu CA ile imzalanmamış veya istenen adlardan/adreslerden biri
    /// SAN'da yok.
    /// </summary>
    public static bool NeedsRenewal(
        X509Certificate2 server,
        X509Certificate2 authority,
        IReadOnlyCollection<string> dnsNames,
        IReadOnlyCollection<IPAddress> addresses,
        DateTimeOffset now)
    {
        if (now + RenewalMargin >= server.NotAfter || now < server.NotBefore || !IsIssuedBy(server, authority, now))
        {
            return true;
        }

        var san = server.Extensions.OfType<X509SubjectAlternativeNameExtension>().FirstOrDefault();
        if (san is null)
        {
            return true;
        }

        var presentNames = san.EnumerateDnsNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var presentAddresses = san.EnumerateIPAddresses().ToHashSet();
        return !dnsNames.All(presentNames.Contains) || !addresses.All(presentAddresses.Contains);
    }

    /// <summary>Zincir yalnızca bu CA'ya güvenilerek doğrulanır (sistem kök deposu kullanılmaz).</summary>
    public static bool IsIssuedBy(X509Certificate2 server, X509Certificate2 authority, DateTimeOffset now)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(authority);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationTime = now.UtcDateTime;
        return chain.Build(server);
    }

    /// <summary>Ortak addaki virgül, eşittir vb. X.500 özel karakterleri kaldırılır.</summary>
    private static string Escape(string value) =>
        new(value.Where(c => c is not (',' or '=' or '+' or '<' or '>' or '#' or ';' or '"' or '\\')).ToArray());
}
