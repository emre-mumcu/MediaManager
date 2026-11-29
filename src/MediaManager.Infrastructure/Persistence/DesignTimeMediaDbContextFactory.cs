using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MediaManager.Infrastructure.Persistence;

/// <summary>
/// Yalnızca <c>dotnet ef migrations add</c> için kullanılır; web host'unu başlatmadan (port, dizin, log)
/// bağlamı oluşturur. Migration üretimi veritabanına bağlanmaz.
/// </summary>
internal sealed class DesignTimeMediaDbContextFactory : IDesignTimeDbContextFactory<MediaDbContext>
{
    public MediaDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<MediaDbContext>();
        SqliteDatabase.Configure(options, Path.Combine(Path.GetTempPath(), "mediamanager-design.db"));
        return new MediaDbContext(options.Options);
    }
}
