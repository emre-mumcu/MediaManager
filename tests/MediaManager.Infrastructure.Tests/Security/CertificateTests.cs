using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using MediaManager.Infrastructure.Security;
using MediaManager.Testing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Infrastructure.Tests.Security;

/// <summary>Yerel kök sertifika ve sunucu sertifikası (ADR-0025 güncellemesi, İB 5.8).</summary>
public sealed class CertificateTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly string[] Names = ["localhost", "sunucu", "sunucu.local"];
    private static readonly IPAddress[] Addresses = [IPAddress.Loopback, IPAddress.IPv6Loopback, IPAddress.Parse("192.168.1.20")];

    // RSA 3072 üretimi yavaş; sınıf içindeki testler aynı CA'yı paylaşır.
    private static readonly Lazy<X509Certificate2> Authority = new(() => CertificateFactory.CreateAuthority("Test Local CA", Now));

    [Fact]
    public void Authority_is_a_long_lived_signing_only_ca()
    {
        var authority = Authority.Value;

        var constraints = authority.Extensions.OfType<X509BasicConstraintsExtension>().Single();
        Assert.True(constraints.CertificateAuthority);
        Assert.Equal(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, authority.Extensions.OfType<X509KeyUsageExtension>().Single().KeyUsages);
        Assert.Equal(CertificateFactory.KeySize, authority.GetRSAPublicKey()!.KeySize);
        Assert.True(authority.NotAfter >= (Now + CertificateFactory.AuthorityLifetime - TimeSpan.FromDays(1)).UtcDateTime);
    }

    [Fact]
    public void Server_certificate_is_ios_compatible_and_chains_to_the_authority()
    {
        using var server = CertificateFactory.CreateServer(Authority.Value, "sunucu", Names, Addresses, Now);

        Assert.True(server.HasPrivateKey);
        Assert.True((server.NotAfter - server.NotBefore).TotalDays <= 825, "iOS 825 günden uzun sertifikaya güvenmez");
        Assert.Contains(server.Extensions.OfType<X509EnhancedKeyUsageExtension>().Single().EnhancedKeyUsages.Cast<Oid>(), oid => oid.Value == "1.3.6.1.5.5.7.3.1");
        Assert.False(server.Extensions.OfType<X509BasicConstraintsExtension>().Single().CertificateAuthority);
        var san = server.Extensions.OfType<X509SubjectAlternativeNameExtension>().Single();
        Assert.Equal(Names, san.EnumerateDnsNames());
        Assert.Equal(Addresses, san.EnumerateIPAddresses());
        Assert.True(CertificateFactory.IsIssuedBy(server, Authority.Value, Now));
        Assert.False(CertificateFactory.NeedsRenewal(server, Authority.Value, Names, Addresses, Now));
    }

    [Fact]
    public void Server_certificate_is_renewed_when_expiring_or_when_names_or_addresses_change()
    {
        using var server = CertificateFactory.CreateServer(Authority.Value, "sunucu", Names, Addresses, Now);

        Assert.True(CertificateFactory.NeedsRenewal(server, Authority.Value, Names, Addresses, Now + CertificateFactory.ServerLifetime - TimeSpan.FromDays(10)));
        Assert.True(CertificateFactory.NeedsRenewal(server, Authority.Value, Names, [.. Addresses, IPAddress.Parse("192.168.1.77")], Now));
        Assert.True(CertificateFactory.NeedsRenewal(server, Authority.Value, ["localhost", "yeni-ad"], Addresses, Now));
        Assert.False(CertificateFactory.NeedsRenewal(server, Authority.Value, ["localhost"], [IPAddress.Loopback], Now)); // azalma yenileme gerektirmez
    }

    [Fact]
    public void Server_certificate_of_another_authority_is_renewed()
    {
        using var other = CertificateFactory.CreateAuthority("Başka CA", Now);
        using var server = CertificateFactory.CreateServer(other, "sunucu", Names, Addresses, Now);

        Assert.False(CertificateFactory.IsIssuedBy(server, Authority.Value, Now));
        Assert.True(CertificateFactory.NeedsRenewal(server, Authority.Value, Names, Addresses, Now));
    }

    [Fact]
    public void Store_creates_once_reuses_and_regenerates_unreadable_files()
    {
        using var directory = new TemporaryDirectory("mm-cert-");
        var paths = TestPaths(directory.Path);
        var protection = new EphemeralDataProtectionProvider();

        var first = new ServerCertificates(paths, protection, TimeProvider.System, NullLogger<ServerCertificates>.Instance);
        var server = first.GetServerCertificate("Test");
        var publicAuthority = X509CertificateLoader.LoadCertificate(first.GetAuthorityPublicCertificate("Test"));

        var certDirectory = Path.Combine(paths.Data, ServerCertificates.DirectoryName);
        Assert.True(server.HasPrivateKey);
        Assert.False(publicAuthority.HasPrivateKey);
        Assert.True(File.Exists(Path.Combine(certDirectory, ServerCertificates.AuthorityPublicFileName)));
        Assert.True(CertificateFactory.IsIssuedBy(server, publicAuthority, DateTimeOffset.UtcNow));
        Assert.Same(server, first.GetServerCertificate("Test"));

        // Aynı veri dizini, aynı anahtar halkası: yeniden üretilmez.
        var second = new ServerCertificates(paths, protection, TimeProvider.System, NullLogger<ServerCertificates>.Instance);
        Assert.Equal(server.Thumbprint, second.GetServerCertificate("Test").Thumbprint);

        // Parola dosyası şifrelidir ve PFX onsuz açılmaz.
        var keyFile = Path.Combine(certDirectory, ServerCertificates.ServerFileName + ".key");
        Assert.ThrowsAny<CryptographicException>(() =>
            X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(certDirectory, ServerCertificates.ServerFileName), File.ReadAllText(keyFile)));

        // Anahtar halkası değişirse (çözülemez) sertifikalar yeniden üretilir.
        var third = new ServerCertificates(paths, new EphemeralDataProtectionProvider(), TimeProvider.System, NullLogger<ServerCertificates>.Instance);
        Assert.NotEqual(server.Thumbprint, third.GetServerCertificate("Test").Thumbprint);
    }

    private static Application.Abstractions.AppPaths TestPaths(string root) =>
        new(root, Path.Combine(root, "Data"), Path.Combine(root, "Cache"), Path.Combine(root, "Uploads"),
            Path.Combine(root, "Transcoding"), Path.Combine(root, "Backups"), Path.Combine(root, "Logs"));
}
