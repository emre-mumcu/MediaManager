using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using MediaManager.Application.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace MediaManager.Infrastructure.Security;

/// <summary>
/// HTTPS sertifikalarının saklanması ve yenilenmesi (ADR-0025 güncellemesi, Architecture §11).
/// <list type="bullet">
/// <item><c>Data\cert\ca.pfx</c>: yerel kök sertifika; bir kez üretilir. <c>ca.cer</c>: cihazlara eklenecek açık anahtar.</item>
/// <item><c>Data\cert\server.pfx</c>: sunucu sertifikası; açılışta gerekirse yenilenir (süre, makine adı, yerel IPv4 adresleri).</item>
/// <item>PFX parolaları rastgeledir ve Data Protection ile şifreli saklanır (<c>*.pfx.key</c>); anahtar halkası DPAPI ile korunur.</item>
/// </list>
/// Sertifikalar ve parolalar loglanmaz; yalnızca parmak izi ve geçerlilik tarihi loglanır.
/// </summary>
public sealed class ServerCertificates(AppPaths paths, IDataProtectionProvider dataProtection, TimeProvider timeProvider, ILogger<ServerCertificates> logger)
{
    internal const string DirectoryName = "cert";
    internal const string AuthorityFileName = "ca.pfx";
    internal const string AuthorityPublicFileName = "ca.cer";
    internal const string ServerFileName = "server.pfx";
    private const string PasswordSuffix = ".key";
    private const string ProtectorPurpose = "MediaManager.Certificates.v1";

    private readonly Lock _lock = new();
    private readonly IDataProtector _protector = dataProtection.CreateProtector(ProtectorPurpose);
    private X509Certificate2? _server;

    private string Directory => Path.Combine(paths.Data, DirectoryName);

    /// <summary>Kestrel'in kullanacağı sunucu sertifikası (özel anahtarlı). Süreç boyunca bir kez yüklenir.</summary>
    public X509Certificate2 GetServerCertificate(string productName)
    {
        lock (_lock)
        {
            return _server ??= LoadOrCreateServer(productName);
        }
    }

    /// <summary>Kök sertifikanın açık anahtarı (DER); cihazlara güvenilir olarak eklenir. Yoksa üretilir.</summary>
    public byte[] GetAuthorityPublicCertificate(string productName)
    {
        lock (_lock)
        {
            using var authority = LoadOrCreateAuthority(productName);
            return authority.Export(X509ContentType.Cert);
        }
    }

    /// <summary>Sunucunun adları: <c>localhost</c>, makine adı ve <c>makine.local</c> (mDNS).</summary>
    internal static IReadOnlyList<string> LocalDnsNames()
    {
        var machine = Environment.MachineName.ToLowerInvariant();
        return ["localhost", machine, machine + ".local"];
    }

    /// <summary>
    /// Sunucunun adresleri: loopback ve etkin arayüzlerin IPv4 adresleri. IPv6 gizlilik adresleri sık değiştiği için eklenmez;
    /// yerel ağdaki cihazlar IPv4 adresiyle veya makine adıyla bağlanır.
    /// </summary>
    internal static IReadOnlyList<IPAddress> LocalAddresses()
    {
        var addresses = new List<IPAddress> { IPAddress.Loopback, IPAddress.IPv6Loopback };
        foreach (var networkInterface in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (networkInterface.OperationalStatus != OperationalStatus.Up || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            addresses.AddRange(networkInterface.GetIPProperties().UnicastAddresses
                .Select(unicast => unicast.Address)
                .Where(address => address.AddressFamily == AddressFamily.InterNetwork));
        }

        return addresses.Distinct().ToList();
    }

    private X509Certificate2 LoadOrCreateServer(string productName)
    {
        using var authority = LoadOrCreateAuthority(productName);
        var now = timeProvider.GetUtcNow();
        var dnsNames = LocalDnsNames();
        var addresses = LocalAddresses();
        var path = Path.Combine(Directory, ServerFileName);

        if (TryLoad(path) is { } existing)
        {
            if (!CertificateFactory.NeedsRenewal(existing, authority, dnsNames, addresses, now))
            {
                return existing;
            }

            existing.Dispose();
            logger.LogInformation("Sunucu sertifikası yenileniyor (süre, ad veya adres değişti)");
        }

        using var created = CertificateFactory.CreateServer(authority, Environment.MachineName.ToLowerInvariant(), dnsNames, addresses, now);
        Save(path, created);
        logger.LogInformation(
            "Sunucu sertifikası üretildi: {Thumbprint}, geçerlilik sonu {NotAfter:yyyy-MM-dd}, adresler {Addresses}",
            created.Thumbprint, created.NotAfter, string.Join(", ", addresses));
        return TryLoad(path) ?? throw new InvalidOperationException("Sunucu sertifikası kaydedildi ama okunamadı.");
    }

    private X509Certificate2 LoadOrCreateAuthority(string productName)
    {
        var path = Path.Combine(Directory, AuthorityFileName);
        if (TryLoad(path) is { } existing)
        {
            return existing;
        }

        var name = string.Format(CultureInfo.InvariantCulture, "{0} Local CA ({1})", productName, Environment.MachineName);
        using var created = CertificateFactory.CreateAuthority(name, timeProvider.GetUtcNow());
        Save(path, created);
        File.WriteAllBytes(Path.Combine(Directory, AuthorityPublicFileName), created.Export(X509ContentType.Cert));
        logger.LogInformation("Yerel kök sertifika üretildi: {Thumbprint}, geçerlilik sonu {NotAfter:yyyy-MM-dd}", created.Thumbprint, created.NotAfter);
        return TryLoad(path) ?? throw new InvalidOperationException("Kök sertifika kaydedildi ama okunamadı.");
    }

    private void Save(string path, X509Certificate2 certificate)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        File.WriteAllBytes(path, certificate.Export(X509ContentType.Pkcs12, password));
        File.WriteAllText(path + PasswordSuffix, _protector.Protect(password));
    }

    /// <summary>Dosya yoksa veya çözülemiyorsa (ör. anahtar halkası değişti) <see langword="null"/>; o zaman yeniden üretilir.</summary>
    private X509Certificate2? TryLoad(string path)
    {
        if (!File.Exists(path) || !File.Exists(path + PasswordSuffix))
        {
            return null;
        }

        try
        {
            var password = _protector.Unprotect(File.ReadAllText(path + PasswordSuffix));
            return X509CertificateLoader.LoadPkcs12FromFile(path, password, X509KeyStorageFlags.DefaultKeySet);
        }
        catch (CryptographicException exception)
        {
            logger.LogWarning(exception, "Sertifika okunamadı, yeniden üretilecek: {File}", Path.GetFileName(path));
            return null;
        }
    }
}
