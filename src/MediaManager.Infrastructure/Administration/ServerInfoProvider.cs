using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Administration;
using MediaManager.Infrastructure.FFmpeg;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Infrastructure.Security;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;

namespace MediaManager.Infrastructure.Administration;

/// <inheritdoc cref="IServerInfo"/>
internal sealed class ServerInfoProvider(
    AppPaths paths,
    FfmpegEnvironment ffmpeg,
    ServerCertificates certificates,
    IServer server,
    IConfiguration configuration) : IServerInfo
{
    public async Task<ServerInfo> GetAsync(CancellationToken cancellationToken)
    {
        var status = await ffmpeg.GetStatusAsync().WaitAsync(cancellationToken);
        var ffmpegInfo = new FfmpegInfo(
            status.IsAvailable, status.Paths?.Ffmpeg, status.VersionText, status.IsVersionSupported, status.NvencAvailable, status.Problem, status.NvencProblem);

        return new ServerInfo(
            Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?",
            RuntimeInformation.FrameworkDescription,
            RuntimeInformation.OSDescription,
            Environment.MachineName,
            Process.GetCurrentProcess().StartTime.ToUniversalTime(),
            paths.Root,
            DatabaseBytes(),
            FreeDiskBytes(),
            server.Features.Get<IServerAddressesFeature>()?.Addresses.ToList() ?? [],
            ServerCertificates.LocalAddresses().Select(address => address.ToString()).ToList(),
            Certificate(),
            ffmpegInfo);
    }

    private long DatabaseBytes()
    {
        var database = Path.Combine(paths.Data, SqliteDatabase.FileName);
        return new[] { database, database + "-wal", database + "-shm" }
            .Where(File.Exists)
            .Sum(file => new FileInfo(file).Length);
    }

    private long? FreeDiskBytes()
    {
        try
        {
            return Path.GetPathRoot(paths.Root) is { Length: > 0 } root ? new DriveInfo(root).AvailableFreeSpace : null;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Sertifika yalnızca zaten üretilmişse okunur; bilgi ekranı sertifika üretmez.</summary>
    private CertificateInfo? Certificate()
    {
        if (!File.Exists(Path.Combine(paths.Data, ServerCertificates.DirectoryName, ServerCertificates.ServerFileName)))
        {
            return null;
        }

        var certificate = certificates.GetServerCertificate(configuration["MediaManager:ProductName"] ?? string.Empty);
        var names = certificate.Extensions.OfType<X509SubjectAlternativeNameExtension>()
            .SelectMany(extension => extension.EnumerateDnsNames().Concat(extension.EnumerateIPAddresses().Select(ip => ip.ToString())))
            .ToList();
        return new CertificateInfo(certificate.GetCertHashString(HashAlgorithmName.SHA256), certificate.NotAfter.ToUniversalTime(), names);
    }
}
