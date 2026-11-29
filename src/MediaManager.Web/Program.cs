using MediaManager.Web.Hosting;
using MediaManager.Web.Logging;
using Serilog;

Log.Logger = LoggingSetup.CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    var paths = builder.AddMediaManagerPaths();
    builder.AddMediaManagerLogging(paths);

    // İB 2.3: port seçimi, loopback dinleme ve yerel ağ kısıtı burada eklenecek.

    var app = builder.Build();

    app.UseMiddleware<CorrelationIdMiddleware>();
    app.UseSerilogRequestLogging();

    app.Logger.LogInformation("Veri dizini: {DataRoot}", paths.Root);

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
