using MediaManager.Application.Abstractions;
using MediaManager.Application.Artworks;
using MediaManager.Application.Playback;
using MediaManager.Application.Scanning;
using MediaManager.Infrastructure.Identity;
using MediaManager.Infrastructure.Imaging;
using MediaManager.Infrastructure.FFmpeg;
using MediaManager.Infrastructure.FileSystem;
using MediaManager.Infrastructure.Health;
using MediaManager.Infrastructure.Jobs;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Infrastructure.Processes;
using MediaManager.Infrastructure.Security;
using MediaManager.Infrastructure.Streaming;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Infrastructure;

/// <summary>Infrastructure servislerinin DI kaydı. Web yalnızca bu giriş noktasını kullanır (Architecture.md §3).</summary>
public static class DependencyInjection
{
    /// <summary>Sağlık kontrolü adları (<c>/health</c> çıktısındaki anahtarlar).</summary>
    public static class HealthCheckNames
    {
        public const string Database = "database";
        public const string Ffmpeg = "ffmpeg";
        public const string Nvenc = "nvenc";
        public const string DiskSpace = "disk";
    }

    public static IServiceCollection AddMediaManagerInfrastructure(
        this IServiceCollection services,
        AppPaths paths,
        IConfiguration configuration)
    {
        services.AddMediaManagerAccountStore(paths);
        services.AddSingleton<ServerCertificates>();
        services.AddScoped<DatabaseMigrator>();
        services.AddSingleton<IDbWriteGate, DbWriteGate>();

        services.AddSingleton<IMediaFileSystem, LocalMediaFileSystem>();
        services.Configure<SourceMonitorOptions>(configuration.GetSection(SourceMonitorOptions.SectionName));
        services.AddHostedService<SourceHealthMonitor>();
        services.AddHostedService<TemporaryDirectoryJanitor>();
        services.AddOptions<ScanningOptions>()
            .Bind(configuration.GetSection(ScanningOptions.SectionName))
            .Validate(scanning => scanning.IsValid(), "MediaManager:Scanning süreleri pozitif olmalı.")
            .ValidateOnStart();
        services.AddHostedService<FolderWatcher>();
        services.AddHostedService<ScanSchedulerService>();

        services.AddSingleton<JobChannel>();
        services.AddScoped<IJobQueue, JobQueue>();
        services.AddSingleton<RunningJobs>();
        services.AddScoped<Application.Jobs.IJobControl, JobControl>();
        services.AddSingleton<Application.Administration.IServerInfo, Administration.ServerInfoProvider>();
        services.AddScoped<Application.Settings.ISettingsStore, Settings.SettingsStore>();
        services.Configure<Application.Backup.BackupOptions>(configuration.GetSection(Application.Backup.BackupOptions.SectionName));
        services.AddSingleton<Backup.BackupPasswordStore>();
        services.AddSingleton<Application.Backup.IBackupPassword>(provider => provider.GetRequiredService<Backup.BackupPasswordStore>());
        services.AddScoped<Application.Backup.IBackupArchiver, Backup.BackupArchiver>();
        services.AddScoped<Application.Backup.IRestoreStager, Backup.RestoreStager>();
        services.AddScoped<Backup.RestoreFinalizer>();
        services.AddScoped<Application.Storage.IStorageMaintenance, Storage.StorageMaintenance>();
        services.AddSingleton<Application.Storage.IDataRootStore, Storage.DataRootStore>();
        services.AddHostedService<JobWorker>();

        services.Configure<FfmpegOptions>(configuration.GetSection(FfmpegOptions.SectionName));
        services.AddSingleton<WindowsJobObject>();
        services.AddSingleton<ProcessRunner>();
        services.AddSingleton<FfmpegEnvironment>();
        services.AddScoped<IFfmpegConfiguration, FfmpegConfiguration>();
        services.AddSingleton<IMediaProbe, FfprobeClient>();
        services.AddSingleton<IVideoFrameSource, FfmpegFrameSource>();
        services.Configure<SubtitleOptions>(configuration.GetSection(SubtitleOptions.SectionName));
        services.AddSingleton<ISubtitleConverter, FfmpegSubtitleConverter>();
        services.Configure<StreamingOptions>(configuration.GetSection(StreamingOptions.SectionName));
        services.AddSingleton<HlsSessionManager>();
        services.AddSingleton<IStreamingSessions>(provider => provider.GetRequiredService<HlsSessionManager>());
        services.AddHostedService<HlsSessionJanitor>();
        services.AddSingleton<IArtworkRenderer, SkiaArtworkRenderer>();
        services.AddSingleton<IPhotoImaging, SkiaPhotoImaging>();
        services.AddScoped<Application.Search.ISearchIndex, Search.Fts5SearchIndex>();
        services.Configure<ArtworkOptions>(configuration.GetSection(ArtworkOptions.SectionName));
        services.AddOptions<PlaybackOptions>()
            .Bind(configuration.GetSection(PlaybackOptions.SectionName))
            .Validate(ValidThresholds, "MediaManager:Playback eşikleri geçersiz (0 < devam < tamamlandı ≤ 100).")
            .ValidateOnStart();
        services.AddHostedService<FfmpegStartupProbe>();

        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>(HealthCheckNames.Database)
            .AddCheck<FfmpegHealthCheck>(HealthCheckNames.Ffmpeg)
            .AddCheck<NvencHealthCheck>(HealthCheckNames.Nvenc)
            .AddCheck<DiskSpaceHealthCheck>(HealthCheckNames.DiskSpace);

        return services;
    }

    /// <summary>
    /// Veritabanı, Data Protection ve Identity (kullanıcı hesapları, 2FA). Web uygulaması ve <c>reset-admin</c> komut satırı
    /// aracı (Architecture §5.7) ortak kullanır; arka plan servisi, FFmpeg veya iş kuyruğu içermez.
    /// </summary>
    public static IServiceCollection AddMediaManagerAccountStore(this IServiceCollection services, AppPaths paths)
    {
        var databasePath = Path.Combine(paths.Data, SqliteDatabase.FileName);
        services.AddSingleton(TimeProvider.System);
        services.AddMediaManagerDataProtection(paths);
        services.AddDbContext<MediaDbContext>(options => SqliteDatabase.Configure(options, databasePath));
        services.AddScoped<IMediaDbContext>(provider => provider.GetRequiredService<MediaDbContext>());
        services.AddMediaManagerIdentity();
        services.AddScoped<IUserAccounts, UserAccounts>();
        return services;
    }

    private static bool ValidThresholds(PlaybackOptions options)
    {
        try
        {
            options.ToThresholds();
            return true;
        }
        catch (Domain.Common.DomainException)
        {
            return false;
        }
    }
}
