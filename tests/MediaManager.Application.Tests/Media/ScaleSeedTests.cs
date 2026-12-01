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

        await MeasureAsync(output, "Kütüphane 1. sayfa (60 / 10.000)", () => queries.GetLibraryPageAsync(result.MoviesLibraryId, null, null, 1, Ct));
        await MeasureAsync(output, "Kütüphane son sayfa", () => queries.GetLibraryPageAsync(result.MoviesLibraryId, null, null, int.MaxValue, Ct));
        await MeasureAsync(output, "Kütüphane türe göre 1. sayfa", () => queries.GetLibraryPageAsync(result.MoviesLibraryId, "Dram", null, 1, Ct));
        await MeasureAsync(output, "Dizi kütüphanesi 1. sayfa", () => queries.GetLibraryPageAsync(result.ShowsLibraryId, null, null, 1, Ct));
        await MeasureAsync(output, "Kütüphane filtreleri", () => queries.GetLibraryFiltersAsync(result.MoviesLibraryId, Ct));
        await MeasureAsync(output, "Son eklenenler (20)", () => queries.GetRecentlyAddedAsync(result.MoviesLibraryId, 20, Ct));
        await MeasureAsync(output, "Film ayrıntısı", () => queries.GetItemAsync(movieId, Ct));
        await MeasureAsync(output, "Dizi ayrıntısı", () => queries.GetSeriesAsync(seriesId, null, Ct));
    }

    [Fact]
    public async Task Library_pages_are_ordered_counted_and_clamped()
    {
        using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var result = await ScaleSeed.SeedAsync(context, new ScaleSeedOptions { Movies = 130, Series = 0, People = 10 }, Ct);
        var queries = new MediaQueries(context, TestAccess.Administrator(context));

        var first = await queries.GetLibraryPageAsync(result.MoviesLibraryId, null, null, 1, Ct);
        var last = await queries.GetLibraryPageAsync(result.MoviesLibraryId, null, null, 99, Ct);
        var before = await queries.GetLibraryPageAsync(result.MoviesLibraryId, null, null, 0, Ct);

        Assert.Equal((130, 3, MediaQueries.LibraryPageSize), (first.Total, first.PageCount, first.Items.Count));
        Assert.Equal((3, 10), (last.Page, last.Items.Count));
        Assert.Equal(first.Items.Select(i => i.Id), before.Items.Select(i => i.Id));
        var all = await queries.GetLibraryItemsAsync(result.MoviesLibraryId, Ct);
        Assert.Equal(130, all.Select(i => i.Id).Distinct().Count());
        var expected = await context.MediaItems.Where(i => i.LibraryId == result.MoviesLibraryId).OrderBy(i => i.SortTitle).ThenBy(i => i.Id).Select(i => i.Id).ToListAsync(Ct);
        Assert.Equal(expected, all.Select(i => i.Id));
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
