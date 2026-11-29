using MediaManager.Application.Abstractions;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;
using MediaManager.Domain.Playback;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Infrastructure.Persistence;

/// <summary>Uygulamanın tek veritabanı bağlamı (SQLite). Bkz. docs/Database-Design.md.</summary>
public sealed class MediaDbContext(DbContextOptions<MediaDbContext> options) : DbContext(options), IMediaDbContext
{
    public DbSet<MediaLibrary> MediaLibraries => Set<MediaLibrary>();

    public DbSet<LibraryFolder> LibraryFolders => Set<LibraryFolder>();

    public DbSet<MediaItem> MediaItems => Set<MediaItem>();

    public DbSet<MediaFile> MediaFiles => Set<MediaFile>();

    public DbSet<Artwork> Artworks => Set<Artwork>();

    public DbSet<UserItemData> UserItemData => Set<UserItemData>();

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
