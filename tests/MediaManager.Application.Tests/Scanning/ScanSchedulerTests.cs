using MediaManager.Application.Scanning;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Operations;
using MediaManager.Testing;

namespace MediaManager.Application.Tests.Scanning;

/// <summary>Zamanlanmış tarama ve günlük bakım (İB 6.3b).</summary>
public sealed class ScanSchedulerTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Library_is_scanned_when_its_interval_has_passed()
    {
        using var database = await TestDatabase.CreateAsync();
        var due = await AddLibraryAsync(database, "Eski tarama", lastScan: Now.AddMinutes(-361));
        var recent = await AddLibraryAsync(database, "Yeni tarama", lastScan: Now.AddMinutes(-30));
        var never = await AddLibraryAsync(database, "Hiç taranmadı", lastScan: null);

        var (result, queue) = await RunAsync(database);

        Assert.Equal(new[] { due, never }.Order(), result.ScannedLibraries.Order());
        Assert.DoesNotContain((JobKind.LibraryScan, (Guid?)recent), queue.Enqueued);
    }

    [Fact]
    public async Task Disabled_offline_and_unsupported_libraries_are_skipped()
    {
        using var database = await TestDatabase.CreateAsync();
        await AddLibraryAsync(database, "Kapalı", lastScan: null, interval: 0);
        await AddLibraryAsync(database, "Çevrimdışı", lastScan: null, status: SourceStatus.Offline);
        await AddLibraryAsync(database, "Fotoğraflar", lastScan: null, kind: LibraryKind.Photos);

        var (result, _) = await RunAsync(database);

        Assert.Empty(result.ScannedLibraries);
    }

    [Fact]
    public async Task Recent_scan_job_postpones_the_next_one_even_if_it_failed()
    {
        using var database = await TestDatabase.CreateAsync();
        var libraryId = await AddLibraryAsync(database, "Bozuk", lastScan: null);
        await using (var context = database.CreateContext())
        {
            var job = BackgroundJob.Create(JobKind.LibraryScan, JobPriority.Low, Now.AddMinutes(-10), libraryId, maxAttempts: 1);
            job.Start(Now.AddMinutes(-10));
            job.Fail("hata", Now.AddMinutes(-9));
            context.BackgroundJobs.Add(job);
            await context.SaveChangesAsync(Ct);
        }

        var (result, _) = await RunAsync(database);

        Assert.Empty(result.ScannedLibraries);
    }

    [Fact]
    public async Task Maintenance_runs_once_a_day()
    {
        using var database = await TestDatabase.CreateAsync();

        var (first, queue) = await RunAsync(database);
        Assert.True(first.MaintenanceQueued);
        Assert.Contains((JobKind.Maintenance, (Guid?)null), queue.Enqueued);

        await using (var context = database.CreateContext())
        {
            context.BackgroundJobs.Add(BackgroundJob.Create(JobKind.Maintenance, JobPriority.Low, Now.AddHours(-23), null));
            await context.SaveChangesAsync(Ct);
        }

        Assert.False((await RunAsync(database)).Result.MaintenanceQueued);
        Assert.True((await RunAsync(database, Now.AddHours(2))).Result.MaintenanceQueued);
    }

    private static async Task<(ScheduleResult Result, RecordingJobQueue Queue)> RunAsync(TestDatabase database, DateTime? now = null)
    {
        await using var context = database.CreateContext();
        var queue = new RecordingJobQueue();
        var scheduler = new ScanScheduler(context, queue, new FixedTimeProvider(now ?? Now));
        return (await scheduler.EnqueueDueAsync(Ct), queue);
    }

    private static async Task<Guid> AddLibraryAsync(
        TestDatabase database, string name, DateTime? lastScan, int interval = MediaLibrary.DefaultScanIntervalMinutes,
        SourceStatus status = SourceStatus.Online, LibraryKind kind = LibraryKind.Movies)
    {
        var library = MediaLibrary.Create(name, kind, Now.AddDays(-30));
        library.ConfigureScanning(interval, true, Now.AddDays(-30));
        library.AddFolder($@"D:\{name}", Now.AddDays(-30)).UpdateStatus(status, Now);
        if (lastScan is { } scanned)
        {
            library.MarkScanned(scanned);
        }

        await using var context = database.CreateContext();
        context.MediaLibraries.Add(library);
        await context.SaveChangesAsync(Ct);
        return library.Id;
    }
}
