using MediaManager.Application.Abstractions;
using MediaManager.Domain.Accounts;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Metadata;
using MediaManager.Domain.Operations;
using MediaManager.Domain.Photos;
using MediaManager.Domain.Playback;
using MediaManager.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Infrastructure.Persistence;

/// <summary>Uygulamanın tek veritabanı bağlamı (SQLite); Identity tablolarını da içerir (İB 5.1). Bkz. docs/Database-Design.md.</summary>
public sealed class MediaDbContext(DbContextOptions<MediaDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options), IMediaDbContext
{
    public DbSet<MediaLibrary> MediaLibraries => Set<MediaLibrary>();

    public DbSet<LibraryFolder> LibraryFolders => Set<LibraryFolder>();

    public DbSet<MediaItem> MediaItems => Set<MediaItem>();

    public DbSet<MediaFile> MediaFiles => Set<MediaFile>();

    public DbSet<Artwork> Artworks => Set<Artwork>();

    public DbSet<UserItemData> UserItemData => Set<UserItemData>();

    public DbSet<ServerSetting> ServerSettings => Set<ServerSetting>();

    public DbSet<BackupRecord> BackupRecords => Set<BackupRecord>();

    public DbSet<BackgroundJob> BackgroundJobs => Set<BackgroundJob>();

    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<UserDevice> UserDevices => Set<UserDevice>();

    public DbSet<UserLibraryAccess> UserLibraryAccess => Set<UserLibraryAccess>();

    public DbSet<ContentRating> ContentRatings => Set<ContentRating>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<ExternalSubtitle> ExternalSubtitles => Set<ExternalSubtitle>();

    public DbSet<MediaSegment> MediaSegments => Set<MediaSegment>();

    public DbSet<PhotoMetadata> PhotoMetadata => Set<PhotoMetadata>();

    public DbSet<ScanIssue> ScanIssues => Set<ScanIssue>();

    public DbSet<Genre> Genres => Set<Genre>();

    public DbSet<Tag> Tags => Set<Tag>();

    public DbSet<Person> People => Set<Person>();

    public DbSet<MediaPerson> MediaPeople => Set<MediaPerson>();

    public DbSet<Collection> Collections => Set<Collection>();

    public DbSet<CollectionItem> CollectionItems => Set<CollectionItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MediaDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<Enum>().HaveConversion<int>();
    }
}
