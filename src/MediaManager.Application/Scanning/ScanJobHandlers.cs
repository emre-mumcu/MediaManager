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

        await scanner.ScanAsync(libraryId, job.Id, progress, cancellationToken);
        await queue.EnqueueAsync(JobKind.ProbeBatch, JobPriority.Normal, libraryId, job.RequestedByUserId, cancellationToken);
    }
}

/// <summary>Bir kütüphanede analiz bekleyen dosyaların FFprobe analizi; ardından kapak üretimini kuyruğa alır.</summary>
public sealed class ProbeBatchJobHandler(MediaProbeService probeService, IJobQueue queue) : IBackgroundJobHandler
{
    public JobKind Kind => JobKind.ProbeBatch;

    public async Task ExecuteAsync(BackgroundJob job, IJobProgress progress, CancellationToken cancellationToken)
    {
        var libraryId = job.TargetId ?? throw new InvalidOperationException("Analiz işinin hedef kütüphanesi yok.");

        await probeService.ProbePendingAsync(libraryId, progress, cancellationToken);
        await queue.EnqueueAsync(JobKind.ArtworkBatch, JobPriority.Low, libraryId, job.RequestedByUserId, cancellationToken);
    }
}

/// <summary>Posteri olmayan öğeler için video karesinden kapak üretimi (düşük öncelik).</summary>
public sealed class ArtworkBatchJobHandler(Artworks.ArtworkService artworkService) : IBackgroundJobHandler
{
    public JobKind Kind => JobKind.ArtworkBatch;

    public Task ExecuteAsync(BackgroundJob job, IJobProgress progress, CancellationToken cancellationToken) =>
        artworkService.GenerateMissingAsync(
            job.TargetId ?? throw new InvalidOperationException("Kapak işinin hedef kütüphanesi yok."),
            progress,
            cancellationToken);
}
