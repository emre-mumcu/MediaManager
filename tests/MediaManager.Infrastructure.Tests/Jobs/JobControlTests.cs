using System.Diagnostics;
using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Jobs;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Infrastructure.Processes;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Infrastructure.Tests.Jobs;

/// <summary>
/// Arka plan işleri ekranının denetimleri (İB 9.5): çalışan işin iptali başlattığı dış süreci de durdurur (Phase 9 kabul 5),
/// bekleyen iş hemen iptal olur, başarısız iş elle yeniden kuyruğa alınır; her değişiklik sinyal üretir.
/// </summary>
public sealed class JobControlTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly string Ping = Path.Combine(Environment.SystemDirectory, "PING.EXE");

    private readonly WindowsJobObject _jobObject = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Cancelling_a_running_job_stops_its_external_process()
    {
        using var database = await TestDatabase.CreateAsync();
        var handler = new LongProcessHandler(new ProcessRunner(_jobObject));
        var (provider, worker, signals) = Create(database, handler);
        var job = BackgroundJob.Create(JobKind.ProbeBatch, JobPriority.Normal, Now.UtcDateTime);
        await AddAsync(database, job);

        var stopwatch = Stopwatch.StartNew();
        var run = worker.RunAsync(job.Id, Ct);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await using (var scope = provider.CreateAsyncScope())
        {
            Assert.True(await scope.ServiceProvider.GetRequiredService<IJobControl>().CancelAsync(job.Id, Ct));
        }

        await run.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Süre: {stopwatch.Elapsed}"); // ping 30 sn sürerdi
        Assert.Equal(JobStatus.Cancelled, (await LoadAsync(database, job.Id)).Status);
        Assert.Contains(job.Id, signals);
    }

    [Fact]
    public async Task Queued_job_is_cancelled_at_once_and_failed_job_can_be_retried()
    {
        using var database = await TestDatabase.CreateAsync();
        var (provider, worker, signals) = Create(database);
        var queued = BackgroundJob.Create(JobKind.LibraryScan, JobPriority.Normal, Now.UtcDateTime);
        var failed = BackgroundJob.Create(JobKind.ArtworkBatch, JobPriority.Normal, Now.UtcDateTime, maxAttempts: 1);
        failed.Start(Now.UtcDateTime);
        failed.Fail("ffmpeg hata verdi", Now.UtcDateTime);
        var done = BackgroundJob.Create(JobKind.Maintenance, JobPriority.Low, Now.UtcDateTime);
        done.Start(Now.UtcDateTime);
        done.Succeed(Now.UtcDateTime);
        await AddAsync(database, queued, failed, done);

        await using (var scope = provider.CreateAsyncScope())
        {
            var control = scope.ServiceProvider.GetRequiredService<IJobControl>();
            Assert.True(await control.CancelAsync(queued.Id, Ct));
            Assert.False(await control.CancelAsync(done.Id, Ct));
            Assert.False(await control.RetryAsync(done.Id, Ct));
            Assert.True(await control.RetryAsync(failed.Id, Ct));
        }

        await worker.RunAsync(queued.Id, Ct); // iptal edilen iş çalıştırılmaz
        Assert.Equal(JobStatus.Cancelled, (await LoadAsync(database, queued.Id)).Status);
        var retried = await LoadAsync(database, failed.Id);
        Assert.Equal((JobStatus.Queued, 0, null), (retried.Status, retried.Attempt, retried.Error));
        Assert.Equal([queued.Id, failed.Id], signals);

        await using (var scope = provider.CreateAsyncScope())
        {
            var list = await new JobsService(scope.ServiceProvider.GetRequiredService<MediaDbContext>()).ListAsync(JobFilter.Problems, Ct);
            Assert.Equal([queued.Id], list.Select(j => j.Id));
        }
    }

    public void Dispose() => _jobObject.Dispose();

    private static (ServiceProvider Provider, JobWorker Worker, List<Guid> Signals) Create(TestDatabase database, params IBackgroundJobHandler[] handlers)
    {
        var services = new ServiceCollection();
        services.AddDbContext<MediaDbContext>(options => SqliteDatabase.Configure(options, database.DatabasePath));
        services.AddScoped<IMediaDbContext>(provider => provider.GetRequiredService<MediaDbContext>());
        foreach (var handler in handlers)
        {
            services.AddSingleton(handler);
        }

        var signals = new List<Guid>();
        var notifier = new JobChangeNotifier(NullLogger<JobChangeNotifier>.Instance);
        notifier.Changed += id =>
        {
            lock (signals)
            {
                if (!signals.Contains(id))
                {
                    signals.Add(id);
                }
            }
        };
        var channel = new JobChannel();
        var running = new RunningJobs();
        var time = new FixedTimeProvider(Now);
        services.AddSingleton(channel);
        services.AddSingleton(running);
        services.AddSingleton(notifier);
        services.AddSingleton<TimeProvider>(time);
        services.AddLogging();
        services.AddScoped<IJobControl, JobControl>();
        var provider = services.BuildServiceProvider();
        var worker = new JobWorker(channel, provider.GetRequiredService<IServiceScopeFactory>(), time, NullLogger<JobWorker>.Instance, running, notifier);
        return (provider, worker, signals);
    }

    private static async Task AddAsync(TestDatabase database, params BackgroundJob[] jobs)
    {
        await using var context = database.CreateContext();
        context.BackgroundJobs.AddRange(jobs);
        await context.SaveChangesAsync(Ct);
    }

    private static async Task<BackgroundJob> LoadAsync(TestDatabase database, Guid id)
    {
        await using var context = database.CreateContext();
        return await context.BackgroundJobs.AsNoTracking().SingleAsync(j => j.Id == id, Ct);
    }

    /// <summary>FFmpeg yerine uzun süren bir dış süreç (ping) çalıştıran iş; FFmpeg kurulu olmasa da iptal zinciri sınanır.</summary>
    private sealed class LongProcessHandler(ProcessRunner runner) : IBackgroundJobHandler
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public JobKind Kind => JobKind.ProbeBatch;

        public async Task ExecuteAsync(BackgroundJob job, IJobProgress progress, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            await runner.RunAsync(Ping, ["-n", "30", "127.0.0.1"], TimeSpan.FromSeconds(60), cancellationToken);
        }
    }
}
