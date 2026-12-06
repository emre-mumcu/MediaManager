using System.Diagnostics;
using System.Net;
using MediaManager.Application.Search;
using MediaManager.Application.Users;
using MediaManager.Domain.Artworks;
using MediaManager.Domain.Media;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Testing;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Performance;

/// <summary>
/// Hedef ölçekte sunucu yanıt süreleri (İB 11.1, Risks.md §2.1): 10.000 film, 50.000 bölüm, 100.000 fotoğraf; erişimi kısıtlı bir kullanıcı adına
/// HTTP üzerinden (bellek içi sunucu, ağ hariç) her uç için ısınmadan sonra 40 istek, p95. Uzun sürdüğü için yalnızca <c>MM_SCALE_TESTS=1</c> ile çalışır;
/// sonuçlar test çıktısına yazılır ve <c>docs/Performance.md</c> dosyasına işlenir.
/// </summary>
public sealed class ScalePerformanceTests
{
    private const string ScaleVariable = "MM_SCALE_TESTS";
    private const int Warmup = 3;
    private const int Samples = 40;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Target_scale_response_times_meet_the_goals()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(ScaleVariable) == "1", $"Hedef ölçek ölçümü için {ScaleVariable}=1 ayarlayın.");
        var output = TestContext.Current.TestOutputHelper!;
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());

        var watch = Stopwatch.StartNew();
        ScaleSeedResult seed;
        Guid movieId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            seed = await ScaleSeed.SeedAsync(db, ScaleSeedOptions.Target, Ct);
            output.WriteLine($"Seed: {seed.Items} öğe, {watch.Elapsed.TotalSeconds:F0} sn");

            // Her filme aynı önbellek dosyasını gösteren poster (görsel yanıtı ölçümü için).
            var poster = Path.Combine(factory.DataRoot, "Cache", "artwork", "seed", "poster.webp");
            Directory.CreateDirectory(Path.GetDirectoryName(poster)!);
            await File.WriteAllBytesAsync(poster, new byte[40_000], Ct);
            var movies = await db.MediaItems.Where(i => i.Kind == MediaItemKind.Movie).Select(i => i.Id).ToListAsync(Ct);
            db.ChangeTracker.AutoDetectChangesEnabled = false;
            foreach (var chunk in movies.Chunk(2_000))
            {
                db.Artworks.AddRange(chunk.Select(id => Artwork.Create(id, ArtworkType.Poster, ArtworkSource.User, @"artwork\seed\poster.webp", 600, 900, DateTime.UtcNow)));
                db.ChangeTracker.DetectChanges();
                await db.SaveChangesAsync(Ct);
                db.ChangeTracker.Clear();
            }

            movieId = movies[movies.Count / 2];

            // Arama indeksinin tam yeniden oluşturulması (Risks P11: 170.000 öğe < 2 dk).
            await db.Database.ExecuteSqlRawAsync("DELETE FROM search_index;", Ct);
            watch.Restart();
            var indexed = await scope.ServiceProvider.GetRequiredService<ISearchIndex>().RebuildIfEmptyAsync(Ct);
            output.WriteLine($"Arama indeksi yeniden oluşturma: {indexed} öğe, {watch.Elapsed.TotalSeconds:F1} sn");
            Assert.True(watch.Elapsed < TimeSpan.FromMinutes(2));
        }

        var viewer = await factory.CreateUserAsync("izleyici", AppRoles.User, null, false, seed.MoviesLibraryId, seed.ShowsLibraryId, seed.PhotosLibraryId!.Value);
        for (var i = 1; i < 10; i++)
        {
            await factory.CreateUserAsync($"kullanici{i}", AppRoles.User, null, false, seed.MoviesLibraryId);
        }

        client.DefaultRequestHeaders.Add(MediaManagerWebFactory.UserHeader, viewer.ToString());
        var results = new List<(string Name, double P95, double Goal)>
        {
            await MeasureAsync(client, "Ana sayfa", "/", 300),
            await MeasureAsync(client, "Film kütüphanesi 1. sayfa (60 öğe)", $"/libraries/{seed.MoviesLibraryId}", 300),
            await MeasureAsync(client, "Film kütüphanesi 100. sayfa", $"/libraries/{seed.MoviesLibraryId}?page=100", 300),
            await MeasureAsync(client, "Dizi kütüphanesi 1. sayfa", $"/libraries/{seed.ShowsLibraryId}", 300),
            await MeasureAsync(client, "Fotoğraf zaman çizelgesi (100.000)", $"/photos/{seed.PhotosLibraryId}", 300),
            await MeasureAsync(client, "Arama (\"Gölge\")", "/search?q=G%C3%B6lge", 200),
            await MeasureAsync(client, "Arama (yazarken, \"Işı\")", "/search?q=I%C5%9F%C4%B1", 200),
            await MeasureAsync(client, "Film ayrıntısı", $"/items/{movieId}", 300),
            await MeasureAsync(client, "Görsel (önbellekte)", $"/api/img/{movieId}/poster", 50),
        };

        foreach (var (name, p95, goal) in results)
        {
            output.WriteLine($"{name}: p95 {p95:F0} ms (hedef < {goal} ms){(p95 < goal ? string.Empty : "  ✗")}");
        }

        output.WriteLine($"Sunucu süreci belleği (çalışma kümesi): {Process.GetCurrentProcess().WorkingSet64 / 1024 / 1024} MB");
        Assert.All(results, r => Assert.True(r.P95 < r.Goal, $"{r.Name}: p95 {r.P95:F0} ms ≥ {r.Goal} ms"));
    }

    private static async Task<(string Name, double P95, double Goal)> MeasureAsync(HttpClient client, string name, string url, double goalMilliseconds)
    {
        for (var i = 0; i < Warmup; i++)
        {
            using var warm = await client.GetAsync(url, Ct);
            Assert.Equal(HttpStatusCode.OK, warm.StatusCode);
        }

        var samples = new List<double>(Samples);
        for (var i = 0; i < Samples; i++)
        {
            var watch = Stopwatch.StartNew();
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseContentRead, Ct);
            samples.Add(watch.Elapsed.TotalMilliseconds);
        }

        samples.Sort();
        return (name, samples[(int)Math.Ceiling(Samples * 0.95) - 1], goalMilliseconds);
    }
}
