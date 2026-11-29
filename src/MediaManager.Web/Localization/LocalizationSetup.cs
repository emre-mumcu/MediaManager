using Microsoft.AspNetCore.Localization;

namespace MediaManager.Web.Localization;

/// <summary>
/// Yerelleştirme kaydı (Architecture §8.4, ADR-0029). Kültür sırası: kullanıcı tercihi (İB 5.3'te eklenecek)
/// → <c>.AspNetCore.Culture</c> çerezi → kurulumda seçilen sunucu varsayılanı → <c>tr-TR</c>. Tarayıcının <c>Accept-Language</c> başlığı
/// kasıtlı olarak kullanılmaz: kullanıcı başka bir dil seçmedikçe arayüz sunucunun varsayılan dilindedir (P0 §8).
/// </summary>
internal static class LocalizationSetup
{
    public static IServiceCollection AddMediaManagerLocalization(this IServiceCollection services)
    {
        // Kaynaklar, Resources klasöründeki işaret sınıflarıyla aynı adı taşır (ResourcesPath kullanılmaz).
        services.AddLocalization();
        services.Configure<RequestLocalizationOptions>(options =>
        {
            var cultures = AppCultures.Supported.ToList();
            options.DefaultRequestCulture = new RequestCulture(AppCultures.Default);
            options.SupportedCultures = cultures;
            options.SupportedUICultures = cultures;
            options.RequestCultureProviders = [new CookieRequestCultureProvider(), new ServerDefaultCultureProvider()];
            options.ApplyCurrentCultureToResponseHeaders = true;
        });

        return services;
    }
}
