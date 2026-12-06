using MediaManager.Application.Abstractions;
using MediaManager.Application.Jobs;
using MediaManager.Application.Metadata;
using MediaManager.Domain.Common;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediaManager.Application.Scanning;

/// <summary>
/// Bir kütüphanede henüz analiz edilmemiş (<c>ProbedAt</c> boş) dosyaları FFprobe ile analiz eder.
/// Dosya başına iş kaydı tutulmaz; bekleyen iş veriden türetilir (ADR-0016). Yalnızca çevrimiçi klasörler işlenir.
/// </summary>
public sealed class MediaProbeService(
    IMediaDbContext db,
    IMediaProbe probe,
    IDbWriteGate writeGate,
    TimeProvider timeProvider,
    LocalMetadataService metadata,
    ILogger<MediaProbeService> logger)
{
    internal const int ChunkSize = 32;
    internal const int MaxParallelProbes = 4;

    /// <returns>Analiz edilen dosya sayısı.</returns>
    public async Task<int> ProbePendingAsync(Guid libraryId, IJobProgress progress, CancellationToken cancellationToken)
    {
        if (!await probe.IsAvailableAsync(cancellationToken))
        {
            // Dosyalar analiz edilmemiş olarak kalır; FFmpeg kurulunca iş yeniden çalıştırılabilir.
            throw new InvalidOperationException("FFprobe kullanılamıyor; dosyalar analiz edilemedi.");
        }

        var pending = await (
                from file in db.MediaFiles
                join folder in db.LibraryFolders on file.LibraryFolderId equals folder.Id
                join item in db.MediaItems on file.MediaItemId equals item.Id
                where item.Kind != MediaItemKind.Photo && folder.LibraryId == libraryId && folder.Status == SourceStatus.Online && file.State == MediaFileState.Present && file.ProbedAt == null
                orderby file.Id
                select new { File = file, Folder = folder })
            .ToListAsync(cancellationToken);

        var processed = 0;
        foreach (var chunk in pending.Chunk(ChunkSize))
        {
            var results = new ProbeResult[chunk.Length];
            await Parallel.ForEachAsync(
                Enumerable.Range(0, chunk.Length),
                new ParallelOptions { MaxDegreeOfParallelism = MaxParallelProbes, CancellationToken = cancellationToken },
                async (index, token) =>
                {
                    var entry = chunk[index];
                    string fullPath;
                    try
                    {
                        fullPath = entry.Folder.ResolveFullPath(entry.File.RelativePath);
                    }
                    catch (DomainException exception)
                    {
                        results[index] = ProbeResult.Failure(exception.Message);
                        return;
                    }

                    results[index] = await probe.ProbeAsync(fullPath, token);
                });

            var now = timeProvider.GetUtcNow().UtcDateTime;
            for (var i = 0; i < chunk.Length; i++)
            {
                var (file, result) = (chunk[i].File, results[i]);
                if (result.Succeeded)
                {
                    try
                    {
                        file.RecordProbe(result.Container, result.Duration, result.Bitrate, result.Streams, now, result.Tags, result.Chapters);
                    }
                    catch (DomainException exception)
                    {
                        file.RecordProbeFailure(exception.Message, now);
                    }
                }
                else
                {
                    file.RecordProbeFailure(result.Error!, now);
                    logger.LogWarning("Dosya analiz edilemedi: {RelativePath}: {Error}", file.RelativePath, result.Error);
                }
            }

            await using (await writeGate.AcquireAsync(cancellationToken))
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            processed += chunk.Length;

            // Gömülü etiketler artık biliniyor; öğelerin metadata'sı yeniden birleştirilir (ADR-0033).
            await metadata.RefreshAsync(chunk.Where(entry => entry.File.ProbeError is null).Select(entry => entry.File.MediaItemId).ToList(), cancellationToken);
            progress.Report((double)processed / pending.Count, JobMessage.Of(JobMessageKind.ProbeProgress, processed, pending.Count));
        }

        return processed;
    }
}
