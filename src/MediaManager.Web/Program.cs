using MediaManager.Application;
using MediaManager.Infrastructure;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Endpoints;
using MediaManager.Web.Health;
using MediaManager.Web.Hosting;
using MediaManager.Web.Logging;
using MediaManager.Web.Security;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Serilog;

Log.Logger = LoggingSetup.CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    var paths = builder.AddMediaManagerPaths();
    builder.AddMediaManagerLogging(paths);
    var portSelection = builder.ConfigureMediaManagerKestrel();

    builder.Services.AddLocalNetworkRestriction();
    builder.Services.AddMediaManagerApplication();
    builder.Services.AddMediaManagerInfrastructure(paths, builder.Configuration);

    var app = builder.Build();

    await using (var scope = app.Services.CreateAsyncScope())
    {
        await scope.ServiceProvider.GetRequiredService<DatabaseMigrator>().MigrateAsync(app.Lifetime.ApplicationStopping);
    }

    // Sıra: korelasyon kimliği → istek logu → yerel ağ kısıtı (reddedilen istekler de loglanır).
    app.UseMiddleware<CorrelationIdMiddleware>();
    app.UseSerilogRequestLogging();
    app.UseMiddleware<LocalNetworkOnlyMiddleware>();

    // İB 5.4: yalnızca yöneticilere açılacak (FFmpeg yolu gibi sunucu bilgisi içerir).
    app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = HealthReportWriter.WriteAsync });
    app.MapImageEndpoints();

    app.Logger.LogInformation("Veri dizini: {DataRoot}", paths.Root);
    if (portSelection.IsFallback)
    {
        app.Logger.LogWarning(
            "Varsayılan port {DefaultPort} kullanımda; {Port} portu seçildi",
            PortSelector.DefaultPort,
            portSelection.Port);
    }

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
