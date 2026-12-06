using System.Text.Json;
using MediaManager.Testing;

namespace MediaManager.Web.Tests.Architecture;

/// <summary>
/// Uygulama projelerinin (src/) telemetri veya dış izleme paketlerine bağımlı olmadığını doğrular
/// (ADR-0003, Risks.md S5). Kontrol, NuGet lock dosyalarındaki doğrudan ve dolaylı bağımlılıklar üzerinden yapılır.
/// Test araçlarının (tests/) kendi bağımlılıkları bu kuralın kapsamı dışındadır.
/// </summary>
public sealed class OfflineDependencyTests
{
    private static readonly string[] ForbiddenPackagePrefixes =
    [
        "Microsoft.ApplicationInsights",
        "Microsoft.Testing.Extensions.Telemetry",
        "OpenTelemetry",
        "Sentry",
        "Serilog.Sinks.Seq",
        "Serilog.Sinks.ApplicationInsights",
    ];

    [Fact]
    public void Production_projects_have_lock_files()
    {
        var lockFiles = ProductionLockFiles();

        Assert.Equal(4, lockFiles.Count);
    }

    [Fact]
    public void Production_projects_do_not_depend_on_telemetry_packages()
    {
        var violations = ProductionLockFiles()
            .SelectMany(lockFile => PackageIds(lockFile).Select(id => (LockFile: lockFile, Id: id)))
            .Where(entry => ForbiddenPackagePrefixes.Any(prefix =>
                entry.Id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            .Select(entry => $"{Path.GetFileName(Path.GetDirectoryName(entry.LockFile))}: {entry.Id}")
            .ToList();

        Assert.Empty(violations);
    }

    /// <summary>Dışarıya bağlantı kurabilen istemci türleri uygulama kodunda kullanılmaz (İB 11.2). Socket türleri yalnızca yerel adres işlemlerinde geçer.</summary>
    [Fact]
    public void Production_code_does_not_use_outbound_network_clients()
    {
        string[] forbidden = ["HttpClient", "WebRequest", "WebClient", "TcpClient", "UdpClient", "ClientWebSocket", "SmtpClient", "AddHttpClient", "new Ping("];
        var violations = ProductionSources()
            .SelectMany(file => File.ReadLines(file).Select((line, index) => (File: file, Line: line, Number: index + 1)))
            .Where(entry => forbidden.Any(token => entry.Line.Contains(token, StringComparison.Ordinal)))
            .Select(entry => $"{Path.GetRelativePath(RepositoryRoot.Path, entry.File)}:{entry.Number}")
            .ToList();

        Assert.Empty(violations);
    }

    /// <summary>Her FFmpeg/ffprobe medya girdisi yalnızca yerel dosya protokolüyle açılır (İB 11.2, S5).</summary>
    [Fact]
    public void Ffmpeg_media_inputs_are_restricted_to_local_files()
    {
        var violations = ProductionSources()
            .SelectMany(file => File.ReadLines(file).Select((line, index) => (File: file, Line: line, Number: index + 1)))
            .Where(entry => entry.Line.Contains("\"-i\"", StringComparison.Ordinal)
                && !entry.Line.Contains("FfmpegInput.LocalOnly", StringComparison.Ordinal)
                && !entry.Line.Contains("\"lavfi\"", StringComparison.Ordinal))
            .Select(entry => $"{Path.GetRelativePath(RepositoryRoot.Path, entry.File)}:{entry.Number}")
            .ToList();

        Assert.Empty(violations);
    }

    private static IEnumerable<string> ProductionSources() =>
        Directory.EnumerateFiles(Path.Combine(RepositoryRoot.Path, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));

    private static List<string> ProductionLockFiles() =>
        Directory.GetFiles(Path.Combine(RepositoryRoot.Path, "src"), "packages.lock.json", SearchOption.AllDirectories)
            .ToList();

    private static IEnumerable<string> PackageIds(string lockFile)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(lockFile));

        foreach (var framework in document.RootElement.GetProperty("dependencies").EnumerateObject())
        {
            foreach (var package in framework.Value.EnumerateObject())
            {
                yield return package.Name;
            }
        }
    }
}
