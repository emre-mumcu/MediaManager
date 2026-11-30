using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Jobs;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaManager.Infrastructure.Tests.Jobs;

/// <summary>ADR-0016: iş yaşam döngüsü, kurtarma ve tekrar.</summary>
public sealed class JobWorkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Interrupted_and_queued_jobs_are_recovered_in_priority_order()
    {
        using var database = await TestDatabase.CreateAsync();
        var running = BackgroundJob.Create(JobKind.ProbeBatch, JobPriority.Normal, Now.UtcDateTime);
        running.Start(Now.UtcDateTime);
        var queuedLow = BackgroundJob.Create(JobKind.Maintenance, JobPriority.Low, Now.UtcDateTime);
        var queuedHigh = BackgroundJob.Create(JobKind.LibraryScan, JobPriority.High, Now.UtcDateTime.AddSeconds(1));
        var done = BackgroundJob.Create(JobKind.LibraryScan, JobPriority.High, Now.UtcDateTime);
        done.Start(Now.UtcDateTime);
        done.Succeed(Now.UtcDateTime);
        await AddAsync(database, running, queuedLow, queuedHigh, done);

        var (worker, _) = CreateWorker(database);
        var recovered = await worker.RecoverAsync(Ct);

        Assert.Equal([queuedHigh.Id, running.Id, queuedLow.Id], recovered);
        Assert.Equal(JobStatus.Interrupted, (await LoadAsync(database, running.Id)).Status);
    }

    [Fact]
    public async Task Successful_job_is_marked_succeeded()
    {
        using var database = await TestDatabase.CreateAsync();
        var job = BackgroundJob.Create(JobKind.LibraryScan, JobPriority.High, Now.UtcDateTime, Guid.CreateVersion7());
        await AddAsync(database, job);
        var handler = new ScriptedHandler(JobKind.LibraryScan, (_, progress) => progress.Report(0.5, JobMessage.Of(JobMessageKind.ProbeProgress, 1, 2)));

        var (worker, _) = CreateWorker(database, handler);
        await worker.RunAsync(job.Id, Ct);

        var loaded = await LoadAsync(database, job.Id);
        Assert.Equal((JobStatus.Succeeded, 1, 1.0), (loaded.Status, loaded.Attempt, loaded.Progress));
        Assert.Equal(job.TargetId, handler.ReceivedTargetId);
    }

    [Fact]
    public async Task Failing_job_records_error_and_is_scheduled_for_retry()
    {
        using var database = await TestDatabase.CreateAsync();
        var job = BackgroundJob.Create(JobKind.LibraryScan, JobPriority.High, Now.UtcDateTime);
        await AddAsync(database, job);
        var handler = new ScriptedHandler(JobKind.LibraryScan, (_, _) => throw new InvalidOperationException("Klasör okunamadı."));

        var (worker, _) = CreateWorker(database, handler);
        await worker.RunAsync(job.Id, Ct);

        var failed = await LoadAsync(database, job.Id);
        Assert.Equal((JobStatus.Failed, "Klasör okunamadı."), (failed.Status, failed.Error));
        Assert.True(failed.CanRetry);
    }

    [Fact]
    public async Task Job_without_handler_fails_clearly()
    {
        using var database = await TestDatabase.CreateAsync();
        var job = BackgroundJob.Create(JobKind.Backup, JobPriority.Low, Now.UtcDateTime, maxAttempts: 1);
        await AddAsync(database, job);

        var (worker, _) = CreateWorker(database);
        await worker.RunAsync(job.Id, Ct);

        var loaded = await LoadAsync(database, job.Id);
        Assert.Equal(JobStatus.Failed, loaded.Status);
        Assert.Contains("yürütücü yok", loaded.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Queue_does_not_duplicate_active_jobs_for_same_target()
    {
        using var database = await TestDatabase.CreateAsync();
        var target = Guid.CreateVersion7();
        var channel = new JobChannel();

        await using var context = database.CreateContext();
        var queue = new JobQueue(context, channel, new FixedTimeProvider(Now));
        var first = await queue.EnqueueAsync(JobKind.LibraryScan, JobPriority.High, target, null, Ct);
        var second = await queue.EnqueueAsync(JobKind.LibraryScan, JobPriority.High, target, null, Ct);
        var other = await queue.EnqueueAsync(JobKind.ProbeBatch, JobPriority.Normal, target, null, Ct);

        Assert.Equal(first, second);
        Assert.NotEqual(first, other);
        Assert.Equal(2, await context.BackgroundJobs.CountAsync(Ct));
    }

    /// <summary>İB 6.3b: çalışan işe katılınmaz; çalışma sırasında gelen değişiklik bir sonraki işi kuyruğa alır.</summary>
    [Fact]
    public async Task Request_during_a_running_job_queues_one_follow_up()
    {
        using var database = await TestDatabase.CreateAsync();
        var target = Guid.CreateVersion7();
        await using var context = database.CreateContext();
        var queue = new JobQueue(context, new JobChannel(), new FixedTimeProvider(Now));
        var running = await queue.EnqueueAsync(JobKind.LibraryScan, JobPriority.Normal, target, null, Ct);
        (await context.BackgroundJobs.SingleAsync(job => job.Id == running, Ct)).Start(Now.UtcDateTime);
        await context.SaveChangesAsync(Ct);

        var followUp = await queue.EnqueueAsync(JobKind.LibraryScan, JobPriority.Normal, target, null, Ct);
        var again = await queue.EnqueueAsync(JobKind.LibraryScan, JobPriority.Normal, target, null, Ct);

        Assert.NotEqual(running, followUp);
        Assert.Equal(followUp, again);
        Assert.Equal(2, await context.BackgroundJobs.CountAsync(Ct));
    }

    private static (JobWorker Worker, FixedTimeProvider Time) CreateWorker(TestDatabase database, params IBackgroundJobHandler[] handlers)
    {
        var services = new ServiceCollection();
        services.AddDbContext<MediaDbContext>(options => SqliteDatabase.Configure(options, database.DatabasePath));
        services.AddScoped<IMediaDbContext>(provider => provider.GetRequiredService<MediaDbContext>());
        foreach (var handler in handlers)
        {
            services.AddSingleton(handler);
        }

        var time = new FixedTimeProvider(Now);
        var worker = new JobWorker(new JobChannel(), services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), time, NullLogger<JobWorker>.Instance);
        return (worker, time);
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
        return await context.BackgroundJobs.SingleAsync(job => job.Id == id, Ct);
    }

    private sealed class ScriptedHandler(JobKind kind, Action<BackgroundJob, IJobProgress> script) : IBackgroundJobHandler
    {
        public Guid? ReceivedTargetId { get; private set; }

        public JobKind Kind => kind;

        public Task ExecuteAsync(BackgroundJob job, IJobProgress progress, CancellationToken cancellationToken)
        {
            ReceivedTargetId = job.TargetId;
            script(job, progress);
            return Task.CompletedTask;
        }
    }
}
