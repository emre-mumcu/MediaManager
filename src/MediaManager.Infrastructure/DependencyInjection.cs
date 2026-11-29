using MediaManager.Application.Abstractions;
using MediaManager.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Infrastructure;

/// <summary>Infrastructure servislerinin DI kaydı. Web yalnızca bu giriş noktasını kullanır (Architecture.md §3).</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddMediaManagerInfrastructure(this IServiceCollection services, AppPaths paths)
    {
        var databasePath = Path.Combine(paths.Data, SqliteDatabase.FileName);

        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<MediaDbContext>(options => SqliteDatabase.Configure(options, databasePath));
        services.AddScoped<IMediaDbContext>(provider => provider.GetRequiredService<MediaDbContext>());
        services.AddScoped<DatabaseMigrator>();

        return services;
    }
}
