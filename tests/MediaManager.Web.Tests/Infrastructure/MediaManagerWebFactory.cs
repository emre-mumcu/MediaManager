using System.Net;
using MediaManager.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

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

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("MediaManager:Storage:DataRoot", _dataRoot.Path);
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
