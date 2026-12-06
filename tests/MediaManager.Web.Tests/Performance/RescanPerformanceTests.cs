using System.Diagnostics;
using MediaManager.Application.Scanning;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Operations;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Performance;

/// <summary>
/// Değişmemiş kütüphanenin yeniden taranması (Risks §2.1: 165.000 dosya &lt; 3 dk). Diskte hedef ölçekte bir dosya ağacı kurulur
/// (10.000 film, 500 dizide 50.000 bölüm, 100.000 fotoğraf; 1 baytlık dosyalar) ve bir kez <c>%TEMP%\mm-perf-tree</c> altında saklanır.
/// İlk tarama kayıtları oluşturur; ölçülen, hiçbir dosya değişmemişken yapılan ikinci taramadır. Yalnızca <c>MM_SCALE_TESTS=1</c> ile.
/// </summary>
public sealed class RescanPerformanceTests
{
    private static readonly string Tree = Path.Combine(Path.GetTempPath(), "mm-perf-tree");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unchanged_target_scale_library_is_rescanned_within_three_minutes()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MM_SCALE_TESTS") == "1", "MM_SCALE_TESTS=1 değil; yeniden tarama ölçümü atlandı.");
        var output = TestContext.Current.TestOutputHelper!;
        var files = EnsureTree();
        output.WriteLine($"Dosya ağacı: {files} dosya");

        using var factory = new MediaManagerWebFactory();
        var libraries = new List<Guid>();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            var now = DateTime.UtcNow;
            foreach (var (name, kind) in new[] { ("Filmler", LibraryKind.Movies), ("Diziler", LibraryKind.TvShows), ("Fotograflar", LibraryKind.Photos) })
            {
                var library = MediaLibrary.Create(name, kind, now);
                library.AddFolder(Path.Combine(Tree, name), now);
                db.MediaLibraries.Add(library);
                libraries.Add(library.Id);
            }

            await db.SaveChangesAsync(Ct);
        }

        var first = Stopwatch.StartNew();
        var added = 0;
        foreach (var library in libraries)
        {
            added += (await ScanAsync(factory, library)).Added;
        }

        output.WriteLine($"İlk tarama: {added} öğe, {first.Elapsed.TotalSeconds:0} sn");

        // İlk taramanın kuyruğa koyduğu analiz/kapak işleri ölçümü bozmasın.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<MediaDbContext>().BackgroundJobs.Where(job => job.Status == JobStatus.Queued).ExecuteDeleteAsync(Ct);
        }

        var rescan = Stopwatch.StartNew();
        var seen = 0;
        var changed = 0;
        foreach (var library in libraries)
        {
            var summary = await ScanAsync(factory, library);
            seen += summary.FilesSeen;
            changed += summary.Added + summary.Changed + summary.Missing;
        }

        rescan.Stop();
        output.WriteLine($"Değişmemiş yeniden tarama: {seen} dosya, {changed} değişiklik, {rescan.Elapsed.TotalSeconds:0.0} sn (hedef < 180 sn)");

        Assert.Equal(0, changed);
        Assert.True(rescan.Elapsed < TimeSpan.FromMinutes(3), $"yeniden tarama {rescan.Elapsed.TotalSeconds:0} sn");
    }

    private static async Task<ScanSummary> ScanAsync(MediaManagerWebFactory factory, Guid libraryId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<LibraryScanner>().ScanAsync(libraryId, null, new RecordingProgress(), Ct);
    }

    /// <summary>Ağacı yoksa üretir; dosya sayısını döndürür. Tamamlanma işaret dosyasıyla anlaşılır.</summary>
    private static int EnsureTree()
    {
        const int total = 10_000 + (500 * 5 * 20) + 100_000;
        var marker = Path.Combine(Tree, ".complete");
        if (File.Exists(marker))
        {
            return total;
        }

        if (Directory.Exists(Tree))
        {
            Directory.Delete(Tree, recursive: true);
        }

        byte[] content = [0];
        for (var i = 1; i <= 10_000; i++)
        {
            var folder = Directory.CreateDirectory(Path.Combine(Tree, "Filmler", $"Film {i} ({1950 + (i % 76)})"));
            File.WriteAllBytes(Path.Combine(folder.FullName, $"{folder.Name}.mkv"), content);
        }

        for (var s = 1; s <= 500; s++)
        {
            for (var season = 1; season <= 5; season++)
            {
                var folder = Directory.CreateDirectory(Path.Combine(Tree, "Diziler", $"Dizi {s}", $"Season {season:00}"));
                for (var e = 1; e <= 20; e++)
                {
                    File.WriteAllBytes(Path.Combine(folder.FullName, $"Dizi {s} S{season:00}E{e:00}.mkv"), content);
                }
            }
        }

        for (var p = 1; p <= 100_000; p++)
        {
            var taken = new DateTime(2010, 1, 1).AddMinutes(p * 79L);
            var folder = Path.Combine(Tree, "Fotograflar", taken.ToString("yyyy", System.Globalization.CultureInfo.InvariantCulture), taken.ToString("MM", System.Globalization.CultureInfo.InvariantCulture));
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, $"IMG_{p:000000}.jpg"), content);
        }

        File.WriteAllText(marker, string.Empty);
        return total;
    }
}
