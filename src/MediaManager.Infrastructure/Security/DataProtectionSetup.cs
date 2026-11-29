using MediaManager.Application.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Infrastructure.Security;

/// <summary>
/// ASP.NET Core Data Protection anahtarlarının kalıcı ve korumalı saklanması (Architecture §5.8, ADR-0013).
/// Anahtarlar kalıcı olmazsa her yeniden başlatmada oturumlar ve şifrelenmiş 2FA verileri geçersiz olur.
/// </summary>
internal static class DataProtectionSetup
{
    internal const string ApplicationName = "MediaManager";
    internal const string KeysDirectoryName = "keys";

    public static IServiceCollection AddMediaManagerDataProtection(this IServiceCollection services, AppPaths paths)
    {
        services.AddDataProtection()
            .SetApplicationName(ApplicationName)
            .PersistKeysToFileSystem(new DirectoryInfo(KeysDirectory(paths)))
            // Makine kapsamı: servis hesabı değişse bile anahtarlar çözülebilir; güvenlik sınırını dizin ACL'i sağlar.
            .ProtectKeysWithDpapi(protectToLocalMachine: true);

        return services;
    }

    internal static string KeysDirectory(AppPaths paths) => Path.Combine(paths.Data, KeysDirectoryName);
}
