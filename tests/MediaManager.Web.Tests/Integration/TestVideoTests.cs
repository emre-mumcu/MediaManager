using MediaManager.Application.Abstractions;
using MediaManager.Application.Scanning;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>
/// İsteğe bağlı: kullanıcının <c>TestVideo/</c> klasöründeki gerçek videolarla tarama → analiz → kapak hattı.
/// Yalnızca <c>MM_RUN_TESTVIDEO=1</c> iken çalışır (büyük dosyalar normal test süresini uzatmasın diye).
/// Klasör salt okunur kullanılır (CLAUDE.md §7). <c>MM_TEST_EXPORT_DIR</c> verilirse posterler gözle
/// inceleme için oraya kopyalanır.
/// </summary>
public sealed class TestVideoTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Personal_test_videos_are_scanned_probed_and_get_artwork()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MM_RUN_TESTVIDEO") == "1", "MM_RUN_TESTVIDEO=1 değil; TestVideo testi atlandı.");
        var folder = RepositoryRoot.TestVideoDirectory;
        var expected = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Count(VideoFileExtensions.IsVideo)
            : 0;
        Assert.SkipWhen(expected == 0, "TestVideo klasörü yok veya boş.");
        Assert.SkipUnless(FfmpegTestEnvironment.IsAvailable, FfmpegTestEnvironment.SkipReason);

        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        Guid libraryId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            var library = MediaLibrary.Create("TestVideo", LibraryKind.Videos, DateTime.UtcNow);
            library.AddFolder(folder, DateTime.UtcNow);
            db.MediaLibraries.Add(library);
            await db.SaveChangesAsync(Ct);
            libraryId = library.Id;
            await scope.ServiceProvider.GetRequiredService<IJobQueue>().EnqueueAsync(JobKind.LibraryScan, JobPriority.High, libraryId, null, Ct);
        }

        await WaitForAsync(factory, JobKind.ArtworkBatch, libraryId, TimeSpan.FromMinutes(5));

        await using var verify = factory.Services.CreateAsyncScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<MediaDbContext>();
        var items = await verifyDb.MediaItems.Include(i => i.Files).ToListAsync(Ct);
        var posters = await verifyDb.Artworks.Where(a => a.Type == ArtworkType.Poster).ToListAsync(Ct);

        Assert.Equal(expected, items.Count);
        Assert.All(items, item => Assert.Null(item.Files.Single().ProbeError));
        Assert.Equal(expected, posters.Count);

        var export = Environment.GetEnvironmentVariable("MM_TEST_EXPORT_DIR");
        var cache = verify.ServiceProvider.GetRequiredService<AppPaths>().Cache;
        foreach (var poster in posters)
        {
            var item = items.Single(i => i.Id == poster.MediaItemId);
            TestContext.Current.SendDiagnosticMessage(
                $"{item.Title}: kare {TimeSpan.FromTicks(poster.FrameTimeTicks!.Value):mm\\:ss}, {poster.Width}×{poster.Height}");

            if (!string.IsNullOrWhiteSpace(export))
            {
                Directory.CreateDirectory(export);
                var safeName = string.Concat(item.Title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
                File.Copy(Path.Combine(cache, poster.CachePath), Path.Combine(export, $"{safeName}.webp"), overwrite: true);
            }
        }
    }

    private static async Task WaitForAsync(MediaManagerWebFactory factory, JobKind kind, Guid targetId, TimeSpan limit)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(limit);
        while (true)
        {
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var jobs = await scope.ServiceProvider.GetRequiredService<MediaDbContext>().BackgroundJobs.AsNoTracking().ToListAsync(timeout.Token);
                var failed = jobs.FirstOrDefault(job => job.Status == JobStatus.Failed);
                Assert.True(failed is null, $"İş başarısız: {failed?.Kind}: {failed?.Error}");
                if (jobs.Any(job => job.Kind == kind && job.TargetId == targetId && job.Status == JobStatus.Succeeded))
                {
                    return;
                }
            }

            await Task.Delay(500, timeout.Token);
        }
    }
}
