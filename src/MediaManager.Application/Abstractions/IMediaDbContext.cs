using MediaManager.Domain.Accounts;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;
using MediaManager.Domain.Playback;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Abstractions;

/// <summary>
/// Application servislerinin veriye eriştiği sözleşme (ADR-0007). Repository katmanı yoktur;
/// sorgular doğrudan <see cref="DbSet{TEntity}"/> üzerinde yazılır.
/// </summary>
public interface IMediaDbContext
{
    DbSet<MediaLibrary> MediaLibraries { get; }

    DbSet<LibraryFolder> LibraryFolders { get; }

    DbSet<MediaItem> MediaItems { get; }

    DbSet<MediaFile> MediaFiles { get; }

    DbSet<Artwork> Artworks { get; }

    DbSet<UserItemData> UserItemData { get; }

    DbSet<ServerSetting> ServerSettings { get; }

    DbSet<BackgroundJob> BackgroundJobs { get; }

    DbSet<AuditEntry> AuditLog { get; }

    DbSet<UserSession> UserSessions { get; }

    DbSet<UserDevice> UserDevices { get; }

    DbSet<UserLibraryAccess> UserLibraryAccess { get; }

    DbSet<ContentRating> ContentRatings { get; }

    DbSet<Invitation> Invitations { get; }

    DbSet<Notification> Notifications { get; }

    DbSet<ExternalSubtitle> ExternalSubtitles { get; }

    DbSet<ScanIssue> ScanIssues { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
