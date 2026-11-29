using MediaManager.Web.Hosting;
using MediaManager.Web.Logging;
using MediaManager.Web.Security;
using Serilog;

Log.Logger = LoggingSetup.CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    var paths = builder.AddMediaManagerPaths();
    builder.AddMediaManagerLogging(paths);
    var portSelection = builder.ConfigureMediaManagerKestrel();

    builder.Services.AddLocalNetworkRestriction();

    var app = builder.Build();

    // Sıra: korelasyon kimliği → istek logu → yerel ağ kısıtı (reddedilen istekler de loglanır).
    app.UseMiddleware<CorrelationIdMiddleware>();
    app.UseSerilogRequestLogging();
    app.UseMiddleware<LocalNetworkOnlyMiddleware>();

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
