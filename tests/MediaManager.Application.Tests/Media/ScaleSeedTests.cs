using System.Diagnostics;
using MediaManager.Application.Media;
using MediaManager.Domain.Media;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Application.Tests.Media;

/// <summary>
/// Hedef ölçek seed aracı (İB 6.8, Risks P12). Küçük ölçekli test her çalıştırmada aracın doğruluğunu sınar; hedef ölçekli ölçüm
/// uzun sürdüğü için yalnızca <c>MM_SCALE_TESTS=1</c> ortam değişkeniyle çalışır ve süreleri test çıktısına yazar (Phase 11 temeli).
/// </summary>
public sealed class ScaleSeedTests
{
    private const string ScaleVariable = "MM_SCALE_TESTS";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Seed_creates_the_requested_hierarchy_without_duplicate_names()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();

        var result = await ScaleSeed.SeedAsync(context, new ScaleSeedOptions { Movies = 300, Series = 3, SeasonsPerSeries = 2, EpisodesPerSeason = 4, People = 50 }, Ct);

        Assert.Equal((300, 24, 300 + 3 + 6 + 24), (result.Movies, result.Episodes, result.Items));
        Assert.Equal(300, await context.MediaItems.CountAsync(i => i.Kind == MediaItemKind.Movie && i.Files.Count == 1, Ct));
        Assert.Equal(12, await context.Genres.CountAsync(Ct));
        Assert.Equal(50, await context.People.CountAsync(Ct));
        Assert.True(await context.MediaItems.Where(i => i.Kind == MediaItemKind.Movie).AllAsync(i => i.Genres.Any() && i.People.Any(), Ct));
        var library = await new MediaQueries(context, TestAccess.Administrator(context)).GetLibraryItemsAsync(result.MoviesLibraryId, Ct);
        Assert.Equal(300, library.Count);
    }

    [Fact]
    public async Task Target_scale_queries_are_measured()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(ScaleVariable) == "1", $"Hedef ölçek ölçümü için {ScaleVariable}=1 ayarlayın.");
        using var database = await TestDatabase.CreateAsync();
        var watch = Stopwatch.StartNew();
        ScaleSeedResult result;
        await using (var context = database.CreateContext())
        {
            result = await ScaleSeed.SeedAsync(context, ScaleSeedOptions.Target, Ct);
        }

        var output = TestContext.Current.TestOutputHelper!;
        output.WriteLine($"Seed: {result.Items} öğe, {watch.Elapsed.TotalSeconds:F1} sn");
        await using var read = database.CreateContext();
        var queries = new MediaQueries(read, TestAccess.Administrator(read));
        var seriesId = await read.MediaItems.Where(i => i.Kind == MediaItemKind.Series).Select(i => i.Id).FirstAsync(Ct);
        var movieId = await read.MediaItems.Where(i => i.Kind == MediaItemKind.Movie).Select(i => i.Id).FirstAsync(Ct);

        await MeasureAsync(output, "Kütüphane (10.000 film, tümü)", () => queries.GetLibraryItemsAsync(result.MoviesLibraryId, Ct));
        await MeasureAsync(output, "Kütüphane türe göre", () => queries.GetLibraryItemsAsync(result.MoviesLibraryId, "Dram", null, Ct));
        await MeasureAsync(output, "Kütüphane filtreleri", () => queries.GetLibraryFiltersAsync(result.MoviesLibraryId, Ct));
        await MeasureAsync(output, "Son eklenenler (20)", () => queries.GetRecentlyAddedAsync(result.MoviesLibraryId, 20, Ct));
        await MeasureAsync(output, "Film ayrıntısı", () => queries.GetItemAsync(movieId, Ct));
        await MeasureAsync(output, "Dizi ayrıntısı", () => queries.GetSeriesAsync(seriesId, null, Ct));
    }

    /// <summary>Bir ısınma çağrısından sonra beş çağrının en kötüsü yazılır.</summary>
    private static async Task MeasureAsync<T>(ITestOutputHelper output, string name, Func<Task<T>> query)
    {
        await query();
        var worst = TimeSpan.Zero;
        for (var i = 0; i < 5; i++)
        {
            var watch = Stopwatch.StartNew();
            await query();
            worst = watch.Elapsed > worst ? watch.Elapsed : worst;
        }

        output.WriteLine($"{name}: en kötü {worst.TotalMilliseconds:F0} ms");
    }
}
