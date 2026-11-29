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
}
