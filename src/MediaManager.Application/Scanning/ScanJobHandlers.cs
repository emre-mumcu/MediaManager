using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
using MediaManager.Domain.Operations;

namespace MediaManager.Application.Scanning;

/// <summary>Kütüphane taraması; ardından yeni/değişen dosyaların analizini kuyruğa alır.</summary>
public sealed class LibraryScanJobHandler(LibraryScanner scanner, IJobQueue queue) : IBackgroundJobHandler
{
    public JobKind Kind => JobKind.LibraryScan;

    public async Task ExecuteAsync(BackgroundJob job, IJobProgress progress, CancellationToken cancellationToken)
    {
        var libraryId = job.TargetId ?? throw new InvalidOperationException("Tarama işinin hedef kütüphanesi yok.");

        await scanner.ScanAsync(libraryId, progress, cancellationToken);
        await queue.EnqueueAsync(JobKind.ProbeBatch, JobPriority.Normal, libraryId, job.RequestedByUserId, cancellationToken);
    }
}

/// <summary>Bir kütüphanede analiz bekleyen dosyaların FFprobe analizi.</summary>
public sealed class ProbeBatchJobHandler(MediaProbeService probeService) : IBackgroundJobHandler
{
    public JobKind Kind => JobKind.ProbeBatch;

    public Task ExecuteAsync(BackgroundJob job, IJobProgress progress, CancellationToken cancellationToken) =>
        probeService.ProbePendingAsync(
            job.TargetId ?? throw new InvalidOperationException("Analiz işinin hedef kütüphanesi yok."),
            progress,
            cancellationToken);
}
