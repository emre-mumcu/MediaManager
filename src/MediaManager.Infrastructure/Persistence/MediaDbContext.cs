using MediaManager.Application.Abstractions;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Infrastructure.Persistence;

/// <summary>Uygulamanın tek veritabanı bağlamı (SQLite). Bkz. docs/Database-Design.md.</summary>
public sealed class MediaDbContext(DbContextOptions<MediaDbContext> options) : DbContext(options), IMediaDbContext
{
    public DbSet<ServerSetting> ServerSettings => Set<ServerSetting>();

    public DbSet<BackgroundJob> BackgroundJobs => Set<BackgroundJob>();

    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MediaDbContext).Assembly);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<Enum>().HaveConversion<int>();
    }
}
