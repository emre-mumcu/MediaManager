using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using MediaManager.Application.Setup;
using MediaManager.Application.Users;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Identity;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MediaManager.Web.Tests.Infrastructure;

/// <summary>
/// Uygulamayı bellekte (TestServer) çalıştıran uçtan uca test tabanı. Her örnek kendi geçici veri kök
/// dizinini kullanır; gerçek <c>C:\ProgramData\MediaManager*</c> dizinlerine dokunulmaz.
/// <para>
/// Varsayılan olarak kurulum tamamlanmış ve bir test kullanıcısı (<see cref="TestUserName"/>, SuperAdmin) vardır;
/// istekler bir test kimlik doğrulama şemasıyla bu kullanıcı adına yapılır. Giriş ve çerez davranışını sınayan testler
/// <see cref="WithRealAuthentication"/> ile gerçek kimlik çerezini kullanır. İstemciler HTTPS adresi kullanır, çünkü
/// kimlik çerezi Secure'dur.
/// </para>
/// </summary>
public sealed class MediaManagerWebFactory : WebApplicationFactory<Program>
{
    /// <summary>
    /// TestServer istemci IP'si atamaz; istekler varsayılan olarak loopback'ten geliyor sayılır.
    /// Bu başlıkla başka bir kaynak adres taklit edilebilir (ör. yerel ağ kısıtı testleri).
    /// </summary>
    public const string RemoteAddressHeader = "X-Test-Remote-Address";

    /// <summary>Bu başlık varsa test şeması isteği oturumsuz sayar.</summary>
    public const string AnonymousHeader = "X-Test-Anonymous";

    public const string TestUserName = "tester";
    public const string TestPassword = "test-parolasi-123";

    public static readonly Uri BaseUri = new("https://localhost");

    private readonly TemporaryDirectory _dataRoot = new("mm-web-");
    private readonly Dictionary<string, string?> _settings = [];
    private readonly List<Action<IServiceCollection>> _serviceOverrides = [];
    private readonly TestUserContext _testUser = new();
    private bool _completeSetup = true;
    private bool _realAuthentication;

    public MediaManagerWebFactory()
    {
        ClientOptions.BaseAddress = BaseUri;
    }

    public string DataRoot => _dataRoot.Path;

    /// <summary>Kurulumda oluşturulan test kullanıcısının kimliği (kurulum yapılmadıysa boş).</summary>
    public Guid TestUserId => _testUser.Id;

    /// <summary>Yönlendirmeleri izlemeyen, HTTPS adresli istemci ayarları.</summary>
    public static WebApplicationFactoryClientOptions NoRedirect() => new() { AllowAutoRedirect = false, BaseAddress = BaseUri };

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

    /// <summary>Test kimlik doğrulama şeması yerine gerçek kimlik çerezi (giriş, çıkış, çerez testleri).</summary>
    public MediaManagerWebFactory WithRealAuthentication()
    {
        _realAuthentication = true;
        return this;
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        if (_completeSetup)
        {
            // Program migration'ları host başlamadan uyguladı; kurulum kaydı ve test kullanıcısı doğrudan yazılır.
            using var scope = host.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = TestUserName, DisplayName = "Test Kullanıcısı", CreatedAt = DateTime.UtcNow };
            var created = users.CreateAsync(user, TestPassword).GetAwaiter().GetResult();
            if (!created.Succeeded || !users.AddToRoleAsync(user, AppRoles.SuperAdmin).GetAwaiter().GetResult().Succeeded)
            {
                throw new InvalidOperationException("Test kullanıcısı oluşturulamadı.");
            }

            _testUser.Id = user.Id;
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
            if (!_realAuthentication)
            {
                services.AddSingleton(_testUser);
                services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(TestAuthenticationHandler.SchemeName, _ => { });
                services.PostConfigure<AuthenticationOptions>(options => options.DefaultAuthenticateScheme = TestAuthenticationHandler.SchemeName);
            }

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

    internal sealed class TestUserContext
    {
        public Guid Id { get; set; }
    }

    /// <summary>İsteği test kullanıcısı (SuperAdmin) adına doğrular; kullanıcı yoksa veya anonim başlığı varsa doğrulamaz.</summary>
    internal sealed class TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        TestUserContext user) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "Test";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (user.Id == Guid.Empty || Request.Headers.ContainsKey(AnonymousHeader))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var identity = new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                    new Claim(ClaimTypes.Name, TestUserName),
                    new Claim(ClaimTypes.Role, AppRoles.SuperAdmin),
                    new Claim(AppClaimTypes.DisplayName, "Test Kullanıcısı"),
                ],
                SchemeName);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
        }
    }
}
