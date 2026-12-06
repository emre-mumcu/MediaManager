using System.Text.RegularExpressions;
using MediaManager.Application.Abstractions;

namespace MediaManager.Web.Logging;

/// <summary>İndirilebilir log dosyası.</summary>
internal sealed record LogFileInfo(string Name, long SizeBytes, DateTime ModifiedAtUtc);

/// <summary>
/// Log dosyaları (İB 10.3). İstemci yol göndermez: yalnızca Serilog'un ürettiği ad kalıbına uyan (<c>mm-yyyyMMdd.log</c>,
/// boyut sınırında <c>mm-yyyyMMdd_001.log</c>) ve log dizininde bulunan dosyalar listelenir ve sunulur.
/// </summary>
internal static partial class LogFiles
{
    public static IReadOnlyList<LogFileInfo> List(AppPaths paths) =>
        Directory.Exists(paths.Logs)
            ? new DirectoryInfo(paths.Logs).EnumerateFiles("mm-*.log")
                .Where(file => FileNamePattern().IsMatch(file.Name))
                .OrderByDescending(file => file.Name, StringComparer.Ordinal)
                .Select(file => new LogFileInfo(file.Name, file.Length, file.LastWriteTimeUtc))
                .ToList()
            : [];

    /// <summary>Adı kalıba uyan ve log dizininde bulunan dosyanın tam yolu; değilse <c>null</c>.</summary>
    public static string? Resolve(AppPaths paths, string name)
    {
        if (!FileNamePattern().IsMatch(name))
        {
            return null;
        }

        var path = Path.Combine(paths.Logs, name);
        return File.Exists(path) ? path : null;
    }

    [GeneratedRegex(@"^mm-\d{8}(_\d{3})?\.log$", RegexOptions.CultureInvariant)]
    private static partial Regex FileNamePattern();
}
