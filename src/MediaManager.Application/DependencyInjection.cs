using MediaManager.Application.Accounts;
using MediaManager.Application.Artworks;
using MediaManager.Application.Jobs;
using MediaManager.Application.Libraries;
using MediaManager.Application.Metadata;
using MediaManager.Application.Media;
using MediaManager.Application.Playback;
using MediaManager.Application.Scanning;
using MediaManager.Application.Security;
using MediaManager.Application.Setup;
using MediaManager.Application.Users;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Application;

/// <summary>Application servislerinin DI kaydı.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddMediaManagerApplication(this IServiceCollection services)
    {
        services.AddScoped<LibraryScanner>();
        services.AddScoped<LocalMetadataService>();
        services.AddScoped<OrphanMetadataCleanup>();
        services.AddScoped<MetadataEditService>();
        services.AddScoped<MediaProbeService>();
        services.AddScoped<ArtworkService>();
        services.AddScoped<Photos.PhotoProcessingService>();
        services.AddScoped<Photos.PhotoQueries>();
        services.AddScoped<Search.SearchService>();
        services.AddScoped<ArtworkEditService>();
        services.AddScoped<ArtworkQueries>();
        services.AddScoped<LibraryService>();
        services.AddScoped<UnmatchedMediaService>();
        services.AddScoped<SourceHealthService>();
        services.AddScoped<ScanScheduler>();
        services.AddScoped<MissingFileCleanup>();
        services.AddScoped<MediaQueries>();
        services.AddScoped<StreamableFiles>();
        services.AddScoped<PlaybackProgressService>();
        services.AddScoped<UserListService>();
        services.AddScoped<Audit.AuditQueries>();
        services.AddScoped<Settings.SettingsService>();
        services.AddScoped<Backup.BackupService>();
        services.AddScoped<Backup.RestoreService>();
        services.AddScoped<Storage.StorageService>();
        services.AddScoped<Storage.DataRootService>();
        services.AddSingleton<Backup.RestoreCoordinator>();
        services.AddScoped<Administration.DashboardService>();
        services.AddSingleton<Jobs.JobChangeNotifier>();
        services.AddScoped<Jobs.JobsService>();
        services.AddScoped<Media.RecommendationService>();
        services.AddSingleton<Notifications.NotificationNotifier>();
        services.AddScoped<Notifications.NotificationService>();
        services.AddScoped<PlaybackStartService>();
        services.AddScoped<SubtitleService>();
        services.AddScoped<MediaSegmentService>();
        services.AddSingleton<PlaybackMonitor>();
        services.AddScoped<ActiveStreamsService>();
        services.AddSingleton<SubtitleConversions>();
        services.AddScoped<SetupService>();
        services.AddScoped<LoginService>();
        services.AddScoped<SessionService>();
        services.AddScoped<MediaAccess>();
        services.AddScoped<PasswordService>();
        services.AddScoped<UserManagementService>();
        services.AddScoped<InvitationService>();
        services.AddScoped<TwoFactorService>();
        services.AddScoped<SecuritySettings>();
        services.AddScoped<AdminRecoveryService>();
        services.AddMemoryCache();
        services.AddSingleton<SetupState>();

        services.AddScoped<IBackgroundJobHandler, LibraryScanJobHandler>();
        services.AddScoped<IBackgroundJobHandler, ProbeBatchJobHandler>();
        services.AddScoped<IBackgroundJobHandler, ArtworkBatchJobHandler>();
        services.AddScoped<IBackgroundJobHandler, PhotoBatchJobHandler>();
        services.AddScoped<IBackgroundJobHandler, MaintenanceJobHandler>();
        services.AddScoped<IBackgroundJobHandler, Backup.BackupJobHandler>();
        return services;
    }
}
