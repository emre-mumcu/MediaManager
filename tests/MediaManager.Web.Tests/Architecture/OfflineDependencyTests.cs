using System.Text.Json;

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

    private static List<string> ProductionLockFiles() =>
        Directory.GetFiles(Path.Combine(RepositoryRoot(), "src"), "packages.lock.json", SearchOption.AllDirectories)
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

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MediaManager.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("MediaManager.slnx bulunamadı; testler depo içinden çalıştırılmalı.");
    }
}
