namespace MediaManager.Web.Security;

/// <summary>Güvenlik servislerinin DI kaydı.</summary>
internal static class SecuritySetup
{
    public static IServiceCollection AddLocalNetworkRestriction(this IServiceCollection services)
    {
        services.AddSingleton<ServerIpv6Prefixes>();
        services.AddSingleton(provider => new LocalNetworkPolicy(provider.GetRequiredService<ServerIpv6Prefixes>().Current));
        return services;
    }

    /// <summary>Phase 3: kimlik doğrulama yokken tek yerel kullanıcı (İB 5.3'te gerçek kullanıcıyla değiştirilir).</summary>
    public static IServiceCollection AddLocalDevelopmentUser(this IServiceCollection services) =>
        services.AddSingleton<Application.Abstractions.ICurrentUser, LocalDevelopmentUser>();
}
