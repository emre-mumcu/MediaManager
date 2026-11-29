using MediaManager.Application.Abstractions;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>
/// Uçtan uca: kuyruk → JobWorker → tarama → FFprobe analizi, gerçek dosyalar ve gerçek FFprobe ile.
/// FFmpeg yoksa atlanır.
/// </summary>
public sealed class ScanPipelineTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Scanning_a_folder_creates_items_and_probes_their_files()
    {
        using var generator = SyntheticMediaGenerator.TryCreate();
        Assert.SkipWhen(generator is null, FfmpegTestEnvironment.SkipReason);

        using var media = new TemporaryDirectory("mm-library-");
        Directory.CreateDirectory(media.Combine("Babam ve Oğlum (2005)"));
        await generator.CreateAsync(SyntheticProfile.Mp4H264Aac, media.Combine("Babam ve Oğlum (2005)"), "Babam ve Oğlum (2005)", TimeSpan.FromSeconds(3), Ct);
        await generator.CreateAsync(SyntheticProfile.MkvMultiAudio, media.Path, "tatil videosu", TimeSpan.FromSeconds(3), Ct);
        await generator.CreateTruncatedAsync(media.Path, "Bozuk Film (2010)", Ct);
        await File.WriteAllTextAsync(media.Combine("notlar.txt"), "video değil", Ct);

        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var libraryId = await CreateLibraryAsync(factory, media.Path);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IJobQueue>().EnqueueAsync(JobKind.LibraryScan, JobPriority.High, libraryId, null, Ct);
        }

        await WaitForJobAsync(factory, JobKind.ProbeBatch, libraryId);

        await using var verifyScope = factory.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var items = await db.MediaItems.Include(i => i.Files).ThenInclude(f => f.Streams).ToListAsync(Ct);
        Assert.Equal(3, items.Count);

        var movie = Assert.IsType<Movie>(items.Single(i => i.Title == "Babam ve Oğlum"));
        Assert.Equal(2005, movie.Year);
        var movieFile = Assert.Single(movie.Files);
        Assert.NotNull(movieFile.ProbedAt);
        Assert.Null(movieFile.ProbeError);
        Assert.Contains(movieFile.Streams, s => s is { Type: MediaStreamType.Video, Codec: "h264" });

        var video = Assert.IsType<Video>(items.Single(i => i.Title == "tatil videosu"));
        Assert.Equal(["eng", "tur"], video.Files.Single().Streams.Where(s => s.Type == MediaStreamType.Audio).Select(s => s.Language!).Order(StringComparer.Ordinal));

        var broken = items.Single(i => i.Title == "Bozuk Film").Files.Single();
        Assert.NotNull(broken.ProbeError);

        Assert.Equal(SourceStatus.Online, (await db.LibraryFolders.SingleAsync(Ct)).Status);
    }

    private static async Task<Guid> CreateLibraryAsync(MediaManagerWebFactory factory, string folder)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var now = DateTime.UtcNow;
        var library = MediaLibrary.Create("Filmler", LibraryKind.Movies, now);
        library.AddFolder(folder, now);
        db.MediaLibraries.Add(library);
        await db.SaveChangesAsync(Ct);
        return library.Id;
    }

    private static async Task WaitForJobAsync(MediaManagerWebFactory factory, JobKind kind, Guid targetId)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));

        while (true)
        {
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
                var jobs = await db.BackgroundJobs.AsNoTracking().ToListAsync(timeout.Token);
                Assert.DoesNotContain(jobs, job => job.Status == JobStatus.Failed);

                if (jobs.Any(job => job.Kind == kind && job.TargetId == targetId && job.Status == JobStatus.Succeeded))
                {
                    return;
                }
            }

            await Task.Delay(200, timeout.Token);
        }
    }
}
