using MediaManager.Application;
using MediaManager.Application.Setup;
using MediaManager.Infrastructure;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Infrastructure.Settings;
using MediaManager.Web.Components;
using MediaManager.Web.Endpoints;
using MediaManager.Web.Health;
using MediaManager.Web.Hosting;
using MediaManager.Web.Localization;
using MediaManager.Web.Logging;
using MediaManager.Web.Security;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting.WindowsServices;
using Serilog;

// Yönetici hesabı kurtarma (Architecture §5.7): web host'u başlatmadan çalışır ve çıkış koduyla döner.
if (args is [AdminRecoveryCommand.Name, .. var commandArgs])
{
    // Türkçe ve Almanca karakterler eski OEM kod sayfasında bozulur; Windows 10+ konsolu UTF-8 çıktıyı doğru gösterir.
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    return await AdminRecoveryCommand.RunAsync(commandArgs, AdminRecoveryCommand.IsWindowsAdministrator, Console.Out);
}

// Geri yüklemeden sonra yeniden başlatılan süreç önceki sürecin kapanmasını bekler (İB 10.5).
args = ProcessRestarter.WaitForPreviousProcess(args);

Log.Logger = LoggingSetup.CreateBootstrapLogger();

try
{
    // Windows hizmeti olarak (ADR-0024) çalışma dizini System32 olur; içerik kökü uygulama klasörüne sabitlenir.
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions
    {
        Args = args,
        ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null,
    });
    builder.Services.AddMediaManagerWindowsService();

    var paths = builder.AddMediaManagerPaths();
    // Yönetim ekranında kaydedilen sunucu ayarları (İB 10.2) appsettings değerlerinin üstüne biner.
    builder.Configuration.AddMediaManagerDatabaseSettings(builder.Services, paths);
    builder.AddMediaManagerLogging(paths);
    var listen = builder.ConfigureMediaManagerKestrel();
    var portSelection = listen.Port;

    builder.Services.AddLocalNetworkRestriction();
    builder.Services.AddMediaManagerAuthentication();
    builder.Services.AddMediaManagerApplication();
    builder.Services.AddMediaManagerInfrastructure(paths, builder.Configuration);
    builder.Services.AddMediaManagerLocalization();
    builder.Services.AddSingleton<MediaManager.Application.Backup.IMaintenanceMode, MaintenanceMode>();
    builder.Services.AddSingleton<MediaManager.Application.Backup.IApplicationRestarter, ProcessRestarter>();
    // Interactive Server yalnızca küçük adalar içindir (bildirim zili; ADR-0023); varsayılan Static SSR.
    builder.Services.AddRazorComponents().AddInteractiveServerComponents();
    builder.Services.AddCascadingAuthenticationState();

    // Türkçe/Almanca karakterler sayısal varlığa (&#x131;) çevrilmeden yazılır; HTML'e duyarlı karakterler yine kaçışlanır.
    builder.Services.AddWebEncoders(options => options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

    var app = builder.Build();

    bool setupCompleted;
    await using (var scope = app.Services.CreateAsyncScope())
    {
        await scope.ServiceProvider.GetRequiredService<DatabaseMigrator>().MigrateAsync(app.Lifetime.ApplicationStopping);
        await scope.ServiceProvider.GetRequiredService<MediaManager.Infrastructure.Backup.RestoreFinalizer>().FinalizeAsync(app.Lifetime.ApplicationStopping);
        await scope.ServiceProvider.GetRequiredService<SetupService>().AdoptLegacyDevelopmentDataAsync(app.Lifetime.ApplicationStopping);
        await scope.ServiceProvider.GetRequiredService<MediaManager.Application.Search.ISearchIndex>().RebuildIfEmptyAsync(app.Lifetime.ApplicationStopping);
        setupCompleted = await scope.ServiceProvider.GetRequiredService<SetupService>().IsCompletedAsync(app.Lifetime.ApplicationStopping);
    }

    // Sıra: korelasyon kimliği → güvenlik başlıkları (her yanıta) → istek logu → hata sayfası → yerel ağ kısıtı (reddedilen istekler de loglanır;
    // reddedilen istekler hata sayfasına çevrilmez) → kültür → durum kodu sayfaları.
    app.UseMiddleware<CorrelationIdMiddleware>();
    app.UseMiddleware<SecurityHeadersMiddleware>();
    app.UseSerilogRequestLogging();
    app.UseMediaManagerExceptionHandler();
    app.UseMiddleware<LocalNetworkOnlyMiddleware>();
    app.UseRateLimiter();
    app.UseRequestLocalization();
    app.UseMiddleware<MaintenanceMiddleware>();
    app.UseMediaManagerStatusCodePages();
    app.UseMiddleware<SetupGateMiddleware>();

    // Yönlendirme açıkça buradadır: hata ve durum kodu sayfalarının yeniden yürütmesi uç noktayı yeniden seçebilsin
    // (örtük UseRouting en başta çalışır ve yeniden yürütmede tekrar çalışmaz).
    app.UseRouting();
    app.UseAuthentication();
    app.UseMiddleware<InteractiveCircuitAuthenticationMiddleware>();
    app.UseMiddleware<MustChangePasswordMiddleware>();
    app.UseMiddleware<RequireTwoFactorMiddleware>();
    app.UseAuthorization();
    app.UseAntiforgery();

    app.MapStaticAssets().AllowAnonymous();

    // Yalnızca yöneticilere: FFmpeg yolu gibi sunucu bilgisi içerir.
    app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = HealthReportWriter.WriteAsync }).RequireAuthorization(AuthenticationSetup.AdministratorPolicy);
    app.MapImageEndpoints();
    app.MapStreamEndpoints();
    app.MapPhotoEndpoints();
    app.MapProgressEndpoints();
    app.MapPlaybackEndpoints();
    app.MapSubtitleEndpoints();
    app.MapCultureEndpoints();
    app.MapThemeEndpoints();
    app.MapCertificateEndpoints();
    app.MapAccountEndpoints();
    app.MapAdminEndpoints();
    app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

    app.Logger.LogInformation("Veri dizini: {DataRoot}", paths.Root);
    if (portSelection.IsFallback)
    {
        app.Logger.LogWarning(
            "Varsayılan port {DefaultPort} kullanımda; {Port} portu seçildi",
            PortSelector.DefaultPort,
            portSelection.Port);
    }

    // Kestrel dinlemeye başladıktan sonra: bağlanma adresleri ve (kurulum yapılmadıysa) kurulum sihirbazı adresi.
    // Varsayılan hesap yoktur; SuperAdmin kurulum sihirbazında oluşturulur. Kimlik bilgileri loglanmaz (CLAUDE.md §5).
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        foreach (var url in AccessUrls.Build(portSelection.Port, listen.LocalNetwork, MediaManager.Infrastructure.Security.ServerCertificates.LocalAddresses()))
        {
            app.Logger.LogInformation("Adres: {Url}", url);
        }

        if (!setupCompleted)
        {
            app.Logger.LogWarning(
                "İlk kurulum yapılmadı. Yönetici hesabını oluşturmak için bu bilgisayarda açın: {SetupUrl}",
                AccessUrls.Setup(portSelection.Port));
        }
    });

    await app.RunAsync();
}
catch (Exception exception) when (exception is not HostAbortedException)
{
    Log.Fatal(exception, "Uygulama başlatılamadı");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}

return 0;
