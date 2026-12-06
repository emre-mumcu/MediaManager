using System.Diagnostics;
using System.Globalization;
using System.Text.Encodings.Web;
using MediaManager.Application.Backup;
using MediaManager.Web.Resources;
using Microsoft.Extensions.Localization;

namespace MediaManager.Web.Hosting;

/// <inheritdoc cref="IMaintenanceMode"/>
internal sealed class MaintenanceMode : IMaintenanceMode
{
    private volatile bool _active;

    public bool IsActive => _active;

    public void Enter() => _active = true;

    public void Exit() => _active = false;
}

/// <summary>
/// Bakım modunda (geri yükleme, İB 10.5) bütün isteklere 503 ve kendini yenileyen bakım sayfası döner; yalnızca stil dosyaları sunulur.
/// </summary>
internal sealed class MaintenanceMiddleware(RequestDelegate next, IMaintenanceMode maintenance)
{
    internal const int RefreshSeconds = 10;
    private static readonly string[] AllowedPrefixes = ["/css/", "/lib/"];

    public async Task InvokeAsync(HttpContext context, IStringLocalizer<UiText> text, HtmlEncoder encoder)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (!maintenance.IsActive || AllowedPrefixes.Any(prefix => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            await next(context);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.RetryAfter = RefreshSeconds.ToString(CultureInfo.InvariantCulture);
        context.Response.ContentType = "text/html; charset=utf-8";
        var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        await context.Response.WriteAsync(
            $"""
            <!DOCTYPE html>
            <html lang="{encoder.Encode(language)}" data-bs-theme="dark">
            <head>
            <meta charset="utf-8" />
            <meta name="viewport" content="width=device-width, initial-scale=1" />
            <meta http-equiv="refresh" content="{RefreshSeconds}" />
            <title>{encoder.Encode(text["Maintenance.Title"])}</title>
            <link rel="stylesheet" href="/css/app.css" />
            </head>
            <body class="d-flex align-items-center justify-content-center min-vh-100 p-4">
            <main class="text-center">
            <h1 class="h3">{encoder.Encode(text["Maintenance.Title"])}</h1>
            <p class="text-body-secondary">{encoder.Encode(text["Maintenance.Message"])}</p>
            </main>
            </body>
            </html>
            """,
            context.RequestAborted);
    }
}

/// <summary>
/// Uygulamayı yeniden başlatır (ADR-0036). Konsolda aynı komutla yeni bir süreç başlatılır; yeni süreç bu sürecin çıkmasını bekler
/// (<see cref="WaitArgument"/>). Etkileşimsiz (Windows hizmeti) çalışmada çıkış kodu <see cref="RestartExitCode"/> ile kapanılır ve hizmetin
/// kurtarma ayarı yeniden başlatır.
/// </summary>
internal sealed class ProcessRestarter(IHostApplicationLifetime lifetime, ILogger<ProcessRestarter> logger) : IApplicationRestarter
{
    internal const string WaitArgument = "--mm-wait-for-pid=";
    internal const int RestartExitCode = 75;
    private static readonly TimeSpan WaitLimit = TimeSpan.FromMinutes(1);

    public void Restart()
    {
        if (Environment.UserInteractive && Environment.ProcessPath is { } executable)
        {
            var start = new ProcessStartInfo(executable) { UseShellExecute = true };
            var arguments = Environment.GetCommandLineArgs();
            // "dotnet MediaManager.Web.dll" ile çalışıyorsa ilk argüman dll yoludur.
            var skip = string.Equals(Path.GetFileNameWithoutExtension(executable), "dotnet", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
            foreach (var argument in arguments.Skip(skip).Where(a => !a.StartsWith(WaitArgument, StringComparison.Ordinal)))
            {
                start.ArgumentList.Add(argument);
            }

            start.ArgumentList.Add(WaitArgument + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            Process.Start(start);
            logger.LogWarning("Yeni süreç başlatıldı; bu süreç kapanıyor");
        }
        else
        {
            Environment.ExitCode = RestartExitCode;
            logger.LogWarning("Uygulama yeniden başlatılmak üzere kapanıyor (çıkış kodu {ExitCode})", RestartExitCode);
        }

        lifetime.StopApplication();
    }

    /// <summary>Yeniden başlatılan süreç, önceki sürecin çıkmasını bekler ve bekleme argümanını ayıklar.</summary>
    public static string[] WaitForPreviousProcess(string[] args)
    {
        var wait = args.FirstOrDefault(a => a.StartsWith(WaitArgument, StringComparison.Ordinal));
        if (wait is null)
        {
            return args;
        }

        if (int.TryParse(wait[WaitArgument.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var processId))
        {
            try
            {
                using var previous = Process.GetProcessById(processId);
                previous.WaitForExit(WaitLimit);
            }
            catch (ArgumentException)
            {
                // Süreç zaten kapanmış.
            }
        }

        return args.Where(a => a != wait).ToArray();
    }
}
