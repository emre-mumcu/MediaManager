using MediaManager.Application.Jobs;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MediaManager.Infrastructure.Jobs;

/// <summary>
/// Kuyruktaki işleri sırayla yürütür (ADR-0016). Başlangıçta yarım kalan işleri kurtarır.
/// İş durumu ve ilerleme, işin kendi veritabanı değişikliklerinden ayrı bir bağlamda kaydedilir;
/// böylece ilerleme kaydı işin yarım değişikliklerini yanlışlıkla kalıcı hale getirmez.
/// Phase 3'te tek işçi vardır; paralel işçiler Phase 6'da eklenir.
/// </summary>
internal sealed class JobWorker(
    JobChannel channel,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<JobWorker> logger,
    RunningJobs? running = null,
    JobChangeNotifier? notifier = null) : BackgroundService
{
    private readonly RunningJobs _running = running ?? new RunningJobs();

    internal static readonly TimeSpan ProgressSaveInterval = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        foreach (var jobId in await RecoverAsync(stoppingToken))
        {
            channel.Publish(jobId);
        }

        await foreach (var jobId in channel.Reader.ReadAllAsync(stoppingToken))
        {
            await RunAsync(jobId, stoppingToken);
        }
    }

    /// <summary>Çalışırken kesilmiş işleri <see cref="JobStatus.Interrupted"/> yapar; kuyruğa geri alınacak işleri döndürür.</summary>
    internal async Task<IReadOnlyList<Guid>> RecoverAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();

        var running = await db.BackgroundJobs.Where(job => job.Status == JobStatus.Running).ToListAsync(cancellationToken);
        foreach (var job in running)
        {
            job.MarkInterrupted();
        }

        await db.SaveChangesAsync(cancellationToken);
        if (running.Count > 0)
        {
            logger.LogWarning("{Count} yarım kalmış iş yeniden kuyruğa alınıyor", running.Count);
        }

        return await db.BackgroundJobs
            .Where(job => job.Status == JobStatus.Queued || job.Status == JobStatus.Interrupted)
            .OrderBy(job => job.Priority).ThenBy(job => job.CreatedAt)
            .Select(job => job.Id)
            .ToListAsync(cancellationToken);
    }

    internal async Task RunAsync(Guid jobId, CancellationToken stoppingToken)
    {
        await using var trackingScope = scopeFactory.CreateAsyncScope();
        var trackingDb = trackingScope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var job = await trackingDb.BackgroundJobs.SingleOrDefaultAsync(j => j.Id == jobId, stoppingToken);
        if (job is null || job.Status is not (JobStatus.Queued or JobStatus.Interrupted))
        {
            return;
        }

        job.Start(Now());
        await trackingDb.SaveChangesAsync(stoppingToken);
        notifier?.Notify(job.Id);

        await using var workScope = scopeFactory.CreateAsyncScope();
        var handler = workScope.ServiceProvider.GetServices<IBackgroundJobHandler>().SingleOrDefault(h => h.Kind == job.Kind);
        var progress = new ThrottledProgress(job, trackingDb, timeProvider, notifier);
        var jobCancellation = _running.Start(job.Id, stoppingToken);

        try
        {
            if (handler is null)
            {
                throw new InvalidOperationException($"{job.Kind} türündeki işler için yürütücü yok.");
            }

            logger.LogInformation("İş başladı: {Kind} {JobId} (deneme {Attempt})", job.Kind, job.Id, job.Attempt);
            await handler.ExecuteAsync(job, progress, jobCancellation.Token);
            job.Succeed(Now());
            logger.LogInformation("İş tamamlandı: {Kind} {JobId}", job.Kind, job.Id);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            job.MarkInterrupted();
            logger.LogInformation("İş uygulama kapanırken kesildi: {Kind} {JobId}", job.Kind, job.Id);
        }
        catch (OperationCanceledException) when (jobCancellation.IsCancellationRequested)
        {
            // Yönetici iptali (İB 9.5): işin başlattığı FFmpeg/FFprobe süreci aynı belirteçle sonlandırılmıştır.
            job.Cancel(Now());
            logger.LogInformation("İş iptal edildi: {Kind} {JobId}", job.Kind, job.Id);
        }
        catch (Exception exception)
        {
            job.Fail(exception.Message, Now());
            logger.LogError(exception, "İş başarısız: {Kind} {JobId}", job.Kind, job.Id);
        }
        finally
        {
            _running.Complete(job.Id);
        }

        await trackingDb.SaveChangesAsync(CancellationToken.None);
        notifier?.Notify(job.Id);

        if (job.CanRetry)
        {
            ScheduleRetry(job, stoppingToken);
        }
    }

    private void ScheduleRetry(BackgroundJob job, CancellationToken stoppingToken)
    {
        var delay = TimeSpan.FromSeconds(5 * Math.Pow(2, job.Attempt - 1));
        logger.LogInformation("İş {Delay} sonra yeniden denenecek: {Kind} {JobId}", delay, job.Kind, job.Id);

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delay, timeProvider, stoppingToken);
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
                var reloaded = await db.BackgroundJobs.SingleAsync(j => j.Id == job.Id, stoppingToken);
                if (reloaded.CanRetry)
                {
                    reloaded.Retry();
                    await db.SaveChangesAsync(stoppingToken);
                    channel.Publish(reloaded.Id);
                    notifier?.Notify(reloaded.Id);
                }
            }
            catch (OperationCanceledException)
            {
                // Uygulama kapanıyor; iş başarısız durumda kalır, elle yeniden denenebilir.
            }
        }, CancellationToken.None);
    }

    private DateTime Now() => timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>İlerlemeyi bellekte günceller, veritabanına en sık <see cref="ProgressSaveInterval"/> aralıkla yazar.</summary>
    private sealed class ThrottledProgress(BackgroundJob job, MediaDbContext trackingDb, TimeProvider timeProvider, JobChangeNotifier? notifier) : IJobProgress
    {
        private DateTimeOffset _lastSaved = DateTimeOffset.MinValue;

        public void Report(double progress, JobMessage? message)
        {
            job.ReportProgress(progress, message?.Format());
            var now = timeProvider.GetUtcNow();
            if (now - _lastSaved >= ProgressSaveInterval)
            {
                _lastSaved = now;
                trackingDb.SaveChanges();
                notifier?.Notify(job.Id);
            }
        }
    }
}
