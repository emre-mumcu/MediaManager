using System.Collections.Concurrent;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Libraries;
using MediaManager.Application.Scanning;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.FileSystem;

/// <summary>
/// Klasör değişikliklerini izler ve sessiz kalınan <see cref="ScanningOptions.WatcherDebounce"/> sonrasında kütüphanenin taramasını
/// kuyruğa alır (Architecture §6.2; kullanıcı kararı 2026-11-30: olay kütüphane taramasını tetikler, alt klasör taraması yok).
/// <list type="bullet">
/// <item>Yalnızca <b>sabit disklerdeki</b> çevrimiçi klasörler izlenir. Ağ paylaşımlarında <see cref="FileSystemWatcher"/> olay
/// kaçırır (P0 §6); çıkarılabilir disklerde açık izleme tanıtıcısı "güvenli kaldır"ı engeller. Bunlar zamanlanmış tarama ve
/// yeniden bağlanma taramasıyla güncellenir.</item>
/// <item>İzlenen klasör listesi her <see cref="SyncInterval"/> sürede veritabanıyla eşitlenir (kütüphane ayarı, klasör durumu).</item>
/// <item>İç tampon taşarsa olay kaybolmuş olabilir; kütüphane yine de taranır ve izleyici yeniden kurulur.</item>
/// </list>
/// Uygulama izlenen klasörlere yazmaz.
/// </summary>
internal sealed class FolderWatcher(
    IServiceScopeFactory scopes,
    IOptionsMonitor<ScanningOptions> options,
    TimeProvider timeProvider,
    ILogger<FolderWatcher> logger) : BackgroundService
{
    internal static readonly TimeSpan SyncInterval = TimeSpan.FromSeconds(60);

    private const int BufferBytes = 64 * 1024;

    private readonly Dictionary<Guid, Watch> _watches = [];
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _pending = new();
    private volatile bool _resyncRequested;

    /// <summary>İzlenen klasör sayısı (testler için).</summary>
    internal int WatchedFolderCount
    {
        get
        {
            lock (_watches)
            {
                return _watches.Count;
            }
        }
    }

    /// <summary>Yol izlenebilir mi: UNC değil ve sabit disk.</summary>
    internal static bool IsWatchable(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || Path.GetPathRoot(path) is not { Length: >= 2 } root)
        {
            return false;
        }

        try
        {
            return new DriveInfo(root).DriveType == DriveType.Fixed;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.CurrentValue;
        if (!settings.BackgroundEnabled)
        {
            logger.LogInformation("Klasör izleme kapalı");
            return;
        }

        var tick = settings.WatcherDebounce < TimeSpan.FromSeconds(5) ? settings.WatcherDebounce : TimeSpan.FromSeconds(5);
        using var timer = new PeriodicTimer(tick, timeProvider);
        var lastSync = DateTimeOffset.MinValue;
        try
        {
            do
            {
                try
                {
                    var now = timeProvider.GetUtcNow();
                    if (_resyncRequested || now - lastSync >= SyncInterval)
                    {
                        _resyncRequested = false;
                        lastSync = now;
                        await SyncAsync(stoppingToken);
                    }

                    await FlushAsync(settings.WatcherDebounce, stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogError(exception, "Klasör izleme turu başarısız oldu");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        finally
        {
            lock (_watches)
            {
                foreach (var watch in _watches.Values)
                {
                    watch.Watcher.Dispose();
                }

                _watches.Clear();
            }
        }
    }

    /// <summary>İzleyicileri veritabanındaki kütüphane ayarlarına ve klasör durumlarına göre kurar veya kaldırır.</summary>
    private async Task SyncAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IMediaDbContext>();
        var kinds = LibraryService.SupportedKinds.ToList();
        var folders = await (
                from folder in db.LibraryFolders.AsNoTracking()
                join library in db.MediaLibraries.AsNoTracking() on folder.LibraryId equals library.Id
                where library.IsEnabled && library.WatchForChanges && kinds.Contains(library.Kind) && folder.Status == SourceStatus.Online
                select new { folder.Id, folder.LibraryId, folder.Path })
            .ToListAsync(cancellationToken);
        var wanted = folders.Where(folder => IsWatchable(folder.Path)).ToDictionary(folder => folder.Id);

        lock (_watches)
        {
            foreach (var (folderId, watch) in _watches.Where(entry => !wanted.ContainsKey(entry.Key) || entry.Value.Broken).ToList())
            {
                watch.Watcher.Dispose();
                _watches.Remove(folderId);
            }

            foreach (var folder in wanted.Values.Where(folder => !_watches.ContainsKey(folder.Id)))
            {
                try
                {
                    _watches[folder.Id] = Start(folder.LibraryId, folder.Path);
                }
                catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
                {
                    // Klasör bu arada çıkarılmış olabilir; sağlık denetimi durumu güncelleyecek.
                    logger.LogWarning("Klasör izlenemiyor: {Folder}: {Reason}", folder.Path, exception.Message);
                }
            }
        }
    }

    private Watch Start(Guid libraryId, string path)
    {
        var watcher = new FileSystemWatcher(path)
        {
            IncludeSubdirectories = true,
            InternalBufferSize = BufferBytes,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite,
        };
        var watch = new Watch(watcher);
        void Changed(object? sender, FileSystemEventArgs args) => _pending[libraryId] = timeProvider.GetUtcNow();
        watcher.Created += Changed;
        watcher.Changed += Changed;
        watcher.Deleted += Changed;
        watcher.Renamed += Changed;
        watcher.Error += (_, args) =>
        {
            logger.LogWarning(args.GetException(), "Klasör izleyicisi hata verdi, yeniden kurulacak: {Folder}", path);
            watch.Broken = true;
            _pending[libraryId] = timeProvider.GetUtcNow();
            _resyncRequested = true;
        };
        watcher.EnableRaisingEvents = true;
        logger.LogInformation("Klasör izleniyor: {Folder}", path);
        return watch;
    }

    /// <summary>Son olaydan bu yana sessiz kalan kütüphanelerin taramasını kuyruğa alır.</summary>
    private async Task FlushAsync(TimeSpan debounce, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var ready = _pending.Where(entry => now - entry.Value >= debounce).ToList();
        if (ready.Count == 0)
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<IJobQueue>();
        foreach (var (libraryId, changedAt) in ready)
        {
            // Bu arada yeni olay geldiyse bekleme sürer.
            if (!_pending.TryRemove(new KeyValuePair<Guid, DateTimeOffset>(libraryId, changedAt)))
            {
                continue;
            }

            await queue.EnqueueAsync(JobKind.LibraryScan, JobPriority.Normal, libraryId, requestedByUserId: null, cancellationToken);
            logger.LogInformation("Klasör değişikliği: kütüphane taraması kuyruğa alındı {LibraryId}", libraryId);
        }
    }

    private sealed class Watch(FileSystemWatcher watcher)
    {
        public FileSystemWatcher Watcher { get; } = watcher;

        public volatile bool Broken;
    }
}
