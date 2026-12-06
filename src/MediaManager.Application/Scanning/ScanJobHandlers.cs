using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Scanning;

/// <summary>Kütüphane taraması; ardından yeni/değişen dosyaların analizini kuyruğa alır.</summary>
public sealed class LibraryScanJobHandler(LibraryScanner scanner, IJobQueue queue, IMediaDbContext db) : IBackgroundJobHandler
{
    public JobKind Kind => JobKind.LibraryScan;

    public async Task ExecuteAsync(BackgroundJob job, IJobProgress progress, CancellationToken cancellationToken)
    {
        var libraryId = job.TargetId ?? throw new InvalidOperationException("Tarama işinin hedef kütüphanesi yok.");

        await scanner.ScanAsync(libraryId, job.Id, progress, cancellationToken);
        if (await db.MediaLibraries.AnyAsync(l => l.Id == libraryId && l.Kind == LibraryKind.Photos, cancellationToken))
        {
            // Galeri: önce fotoğraflar (zaman çizelgesi ve ızgara), sonra galeri videolarının analizi.
            await queue.EnqueueAsync(JobKind.PhotoExifBatch, JobPriority.Normal, libraryId, job.RequestedByUserId, cancellationToken);
        }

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
        artworkService.RefreshAsync(
            job.TargetId ?? throw new InvalidOperationException("Kapak işinin hedef kütüphanesi yok."),
            progress,
            cancellationToken);
}

/// <summary>Photos kütüphanesinde işlenmemiş fotoğraflar: EXIF ve ızgara görseli (İB 8.1–8.2).</summary>
public sealed class PhotoBatchJobHandler(Photos.PhotoProcessingService photos) : IBackgroundJobHandler
{
    public JobKind Kind => JobKind.PhotoExifBatch;

    public Task ExecuteAsync(BackgroundJob job, IJobProgress progress, CancellationToken cancellationToken) =>
        photos.ProcessPendingAsync(
            job.TargetId ?? throw new InvalidOperationException("Fotoğraf işinin hedef kütüphanesi yok."),
            progress,
            cancellationToken);
}
