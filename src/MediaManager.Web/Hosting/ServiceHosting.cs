using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Options;

namespace MediaManager.Web.Hosting;

/// <summary>Windows hizmeti olarak çalışma (ADR-0024, İB 11.4).</summary>
internal static class ServiceHosting
{
    /// <summary>
    /// Hizmet yaşam döngüsünü kaydeder. Konsolda veya testte çalışırken hiçbir şey değiştirmez.
    /// </summary>
    public static void AddMediaManagerWindowsService(this IServiceCollection services)
    {
        services.AddWindowsService();
        if (WindowsServiceHelpers.IsWindowsService())
        {
            services.AddSingleton<IHostLifetime, ExitCodeServiceLifetime>();
        }
    }
}

/// <summary>
/// Standart hizmet yaşam döngüsü, uygulamanın çıkış kodunu hizmet denetimcisine (SCM) iletmez. Geri yükleme sonrası yeniden başlatma
/// (<see cref="ProcessRestarter.RestartExitCode"/>, ADR-0036) için kod <see cref="System.ServiceProcess.ServiceBase.ExitCode"/>'a
/// yazılır. install.ps1 hizmete "sıfır olmayan çıkış kodunda kurtarma eylemi" (<c>sc failureflag</c>) ayarını verdiği için SCM hizmeti
/// yeniden başlatır.
/// </summary>
internal sealed class ExitCodeServiceLifetime(
    IHostEnvironment environment,
    IHostApplicationLifetime applicationLifetime,
    ILoggerFactory loggerFactory,
    IOptions<HostOptions> hostOptions,
    IOptions<WindowsServiceLifetimeOptions> serviceOptions)
    : WindowsServiceLifetime(environment, applicationLifetime, loggerFactory, hostOptions, serviceOptions)
{
    protected override void OnStop()
    {
        base.OnStop();
        ExitCode = Environment.ExitCode;
    }
}
