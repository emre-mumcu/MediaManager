using System.Globalization;
using MediaManager.Application.Abstractions;
using Serilog;

namespace MediaManager.Web.Logging;

/// <summary>Serilog yapılandırması (P0 §13). Loglar yalnızca yerel dosyalara ve konsola yazılır.</summary>
internal static class LoggingSetup
{
    internal const string LogFileName = "mm-.log";
    internal const int RetainedFileCount = 30;
    internal const long FileSizeLimitBytes = 50L * 1024 * 1024;

    internal const string OutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] [{CorrelationId}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

    /// <summary>Uygulama başlamadan önceki hatalar için yalnızca konsola yazan geçici logger.</summary>
    public static Serilog.Core.Logger CreateBootstrapLogger() =>
        new LoggerConfiguration()
            .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture)
            .CreateLogger();

    public static void AddMediaManagerLogging(this WebApplicationBuilder builder, AppPaths paths)
    {
        builder.Services.AddSerilog((_, logger) => logger
            .ReadFrom.Configuration(builder.Configuration)
            .Enrich.FromLogContext()
            .Enrich.With<SensitivePropertyMasker>()
            .WriteTo.Console(
                outputTemplate: OutputTemplate,
                formatProvider: CultureInfo.InvariantCulture)
            .WriteTo.File(
                path: Path.Combine(paths.Logs, LogFileName),
                outputTemplate: OutputTemplate,
                formatProvider: CultureInfo.InvariantCulture,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: RetainedFileCount,
                fileSizeLimitBytes: FileSizeLimitBytes,
                rollOnFileSizeLimit: true));
    }
}
