using MediaManager.Application.Abstractions;
using MediaManager.Application.Scanning;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.FileSystem;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.Tests.FileSystem;

/// <summary>Klasör izleme (İB 6.3b): gerçek dosya sistemi, kısa bekleme süresi.</summary>
public sealed class FolderWatcherTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(@"\\NAS\Filmler")]
    [InlineData(@"Filmler")]
    public void Network_and_relative_paths_are_not_watched(string path) =>
        Assert.False(FolderWatcher.IsWatchable(path));

    [Fact]
    public void Fixed_system_disk_is_watchable() =>
        Assert.True(FolderWatcher.IsWatchable(Path.GetTempPath()));

    [Fact]
    public async Task Changes_in_a_watched_folder_queue_one_scan_after_the_quiet_period()
    {
        using var media = new TemporaryDirectory("mm-watch-");
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await AddLibraryAsync(database, media.Path, watch: true);
        var queue = new RecordingJobQueue();
        await using var provider = Services(database, queue);
        using var watcher = new FolderWatcher(provider.GetRequiredService<IServiceScopeFactory>(), Options(), TimeProvider.System, NullLogger<FolderWatcher>.Instance);

        await watcher.StartAsync(Ct);
        await WaitUntilAsync(() => watcher.WatchedFolderCount == 1);
        for (var i = 0; i < 3; i++)
        {
            await File.WriteAllTextAsync(media.Combine($"Yeni {i} (2026).mkv"), "x", Ct);
        }

        await WaitUntilAsync(() => queue.Enqueued.Count > 0);
        await Task.Delay(TimeSpan.FromSeconds(2), Ct);
        await watcher.StopAsync(Ct);

        Assert.Equal([(JobKind.LibraryScan, (Guid?)libraryId)], queue.Enqueued);
    }

    [Fact]
    public async Task Library_with_watching_off_is_not_watched()
    {
        using var media = new TemporaryDirectory("mm-watch-");
        using var database = await TestDatabase.CreateAsync();
        await AddLibraryAsync(database, media.Path, watch: false);
        await using var provider = Services(database, new RecordingJobQueue());
        using var watcher = new FolderWatcher(provider.GetRequiredService<IServiceScopeFactory>(), Options(), TimeProvider.System, NullLogger<FolderWatcher>.Instance);

        await watcher.StartAsync(Ct);
        await Task.Delay(TimeSpan.FromSeconds(1), Ct);
        await watcher.StopAsync(Ct);

        Assert.Equal(0, watcher.WatchedFolderCount);
    }

    private static IOptions<ScanningOptions> Options() =>
        Microsoft.Extensions.Options.Options.Create(new ScanningOptions { WatcherDebounceSeconds = 1 });

    private static ServiceProvider Services(TestDatabase database, IJobQueue queue)
    {
        var services = new ServiceCollection();
        services.AddScoped<IMediaDbContext>(_ => database.CreateContext());
        services.AddSingleton(queue);
        return services.BuildServiceProvider();
    }

    private static async Task<Guid> AddLibraryAsync(TestDatabase database, string path, bool watch)
    {
        var now = DateTime.UtcNow;
        var library = MediaLibrary.Create("İzlenen", LibraryKind.Movies, now);
        library.ConfigureScanning(MediaLibrary.DefaultScanIntervalMinutes, watch, now);
        library.AddFolder(path, now).UpdateStatus(SourceStatus.Online, now);
        await using MediaDbContext context = database.CreateContext();
        context.MediaLibraries.Add(library);
        await context.SaveChangesAsync(Ct);
        return library.Id;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        while (!condition())
        {
            await Task.Delay(100, timeout.Token);
        }
    }
}
