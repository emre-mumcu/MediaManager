using System.Net;
using MediaManager.Application.Setup;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MediaManager.Web.Tests.Infrastructure;

/// <summary>
/// Uygulamayı bellekte (TestServer) çalıştıran uçtan uca test tabanı. Her örnek kendi geçici veri kök
/// dizinini kullanır; gerçek <c>C:\ProgramData\MediaManager*</c> dizinlerine dokunulmaz.
/// </summary>
public sealed class MediaManagerWebFactory : WebApplicationFactory<Program>
{
    /// <summary>
    /// TestServer istemci IP'si atamaz; istekler varsayılan olarak loopback'ten geliyor sayılır.
    /// Bu başlıkla başka bir kaynak adres taklit edilebilir (ör. yerel ağ kısıtı testleri).
    /// </summary>
    public const string RemoteAddressHeader = "X-Test-Remote-Address";

    private readonly TemporaryDirectory _dataRoot = new("mm-web-");
    private readonly Dictionary<string, string?> _settings = [];
    private readonly List<Action<IServiceCollection>> _serviceOverrides = [];
    private bool _completeSetup = true;

    public string DataRoot => _dataRoot.Path;

    /// <summary>İstemci oluşturulmadan önce çağrılmalıdır.</summary>
    public MediaManagerWebFactory WithSetting(string key, string? value)
    {
        _settings[key] = value;
        return this;
    }

    /// <summary>Uygulamanın servis kayıtlarından sonra çalışır (ör. hata senaryosu için servis değiştirme). İstemciden önce çağrılmalıdır.</summary>
    public MediaManagerWebFactory WithServices(Action<IServiceCollection> configure)
    {
        _serviceOverrides.Add(configure);
        return this;
    }

    /// <summary>
    /// İlk kurulum yapılmamış uygulama (İB 5.2 testleri). Varsayılan olarak fabrika kurulumu tamamlanmış sayar; böylece
    /// diğer testler kurulum kapısına takılmaz.
    /// </summary>
    public MediaManagerWebFactory WithoutSetup()
    {
        _completeSetup = false;
        return this;
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        if (_completeSetup)
        {
            // Program migration'ları host başlamadan uyguladı; tamamlanma kaydı doğrudan yazılır (hesap gerekmez).
            using var scope = host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            db.ServerSettings.Add(new ServerSetting(SetupService.CompletedAtKey, "\"test\"", DateTime.UtcNow, updatedByUserId: null));
            db.SaveChanges();
        }

        return host;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("MediaManager:Storage:DataRoot", _dataRoot.Path);

        // TestServer gerçek port dinlemez, ama Program port seçimini (gerçek TCP sınaması) yine yapar. Paralel test
        // sunucuları 11977–19977 aralığını aynı anda sınayınca çakışıyor ve rastgele testlerde "Boş port bulunamadı"
        // hatası oluşuyordu. Her fabrika işletim sisteminin verdiği boş bir portu sabitler.
        builder.UseSetting("MediaManager:Network:Port", FreeLoopbackPort().ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (var (key, value) in _settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, TestRemoteAddressStartupFilter>());
        builder.ConfigureTestServices(services =>
        {
            foreach (var configure in _serviceOverrides)
            {
                configure(services);
            }
        });
    }

    private static int FreeLoopbackPort()
    {
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _dataRoot.Dispose();
        }
    }

    private sealed class TestRemoteAddressStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress =
                    context.Request.Headers.TryGetValue(RemoteAddressHeader, out var header) && IPAddress.TryParse(header, out var address)
                        ? address
                        : IPAddress.Loopback;
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
