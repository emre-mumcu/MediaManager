using MediaManager.Application.Abstractions;
using MediaManager.Infrastructure.Security;
using MediaManager.Testing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Infrastructure.Tests.Security;

/// <summary>Architecture §5.8: anahtarlar veri dizininde kalıcıdır ve DPAPI ile korunur.</summary>
public sealed class DataProtectionSetupTests
{
    [Fact]
    public void Keys_are_persisted_encrypted_and_survive_a_restart()
    {
        using var directory = new TemporaryDirectory();
        var paths = PathsUnder(directory);

        string protectedPayload;
        using (var first = BuildProvider(paths))
        {
            protectedPayload = first.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("gizli");
        }

        // Yeni bir servis sağlayıcı = uygulamanın yeniden başlaması.
        using (var second = BuildProvider(paths))
        {
            var restored = second.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Unprotect(protectedPayload);
            Assert.Equal("gizli", restored);
        }

        var keyFile = Assert.Single(Directory.GetFiles(DataProtectionSetup.KeysDirectory(paths), "key-*.xml"));
        var keyXml = File.ReadAllText(keyFile);
        Assert.Contains("DpapiXmlDecryptor", keyXml, StringComparison.Ordinal);
        Assert.Contains("encryptedSecret", keyXml, StringComparison.Ordinal);
        Assert.DoesNotContain("<masterKey", keyXml, StringComparison.Ordinal);
    }

    private static ServiceProvider BuildProvider(AppPaths paths) =>
        new ServiceCollection().AddMediaManagerDataProtection(paths).BuildServiceProvider();

    private static AppPaths PathsUnder(TemporaryDirectory directory)
    {
        var data = directory.Combine("Data");
        Directory.CreateDirectory(data);
        return new AppPaths(directory.Path, data, data, data, data, data, data);
    }
}
