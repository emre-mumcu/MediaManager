using System.Net;
using MediaManager.Domain.Libraries;
using MediaManager.Domain.Media;
using MediaManager.Infrastructure.Persistence;
using MediaManager.Web.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace MediaManager.Web.Tests.Integration;

/// <summary>Dizi sayfası, sezon seçici ve bölüm sayfası (İB 6.4a).</summary>
public sealed class SeriesPagesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Series_page_has_season_selector_and_episode_list()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);

        var page = await client.GetStringAsync($"/series/{seed.SeriesId}", Ct);
        Assert.Contains("<h1 id=\"series-title\"", page, StringComparison.Ordinal);
        Assert.Contains($"href=\"series/{seed.SeriesId}?season=2\"", page, StringComparison.Ordinal);
        Assert.Contains($"href=\"series/{seed.SeriesId}?season=0\"", page, StringComparison.Ordinal);
        Assert.Contains(">Özel bölümler</a>", page, StringComparison.Ordinal);
        Assert.Contains("aria-current=\"page\">1. Sezon</a>", page, StringComparison.Ordinal);
        Assert.Contains("Pilot", page, StringComparison.Ordinal);
        Assert.Contains("2. Bölüm", page, StringComparison.Ordinal);
        Assert.Contains($"href=\"items/{seed.PilotId}\"", page, StringComparison.Ordinal);

        var second = await client.GetStringAsync($"/series/{seed.SeriesId}?season=2", Ct);
        Assert.Contains("aria-current=\"page\">2. Sezon</a>", second, StringComparison.Ordinal);
        Assert.DoesNotContain("Pilot", second, StringComparison.Ordinal);

        var library = await client.GetStringAsync($"/libraries/{seed.LibraryId}", Ct);
        Assert.Contains($"href=\"series/{seed.SeriesId}\"", library, StringComparison.Ordinal);
        Assert.DoesNotContain($"href=\"items/{seed.PilotId}\"", library, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Episode_page_shows_the_series_path_and_series_ids_redirect_to_the_series_page()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient(MediaManagerWebFactory.NoRedirect());
        var seed = await SeedAsync(factory);

        var episode = await client.GetStringAsync($"/items/{seed.PilotId}", Ct);
        Assert.Contains($"href=\"series/{seed.SeriesId}\">Dizi</a>", episode, StringComparison.Ordinal);
        Assert.Contains($"href=\"series/{seed.SeriesId}?season=1\">1. Sezon</a>", episode, StringComparison.Ordinal);
        Assert.Contains("1. Bölüm", episode, StringComparison.Ordinal);

        var untitled = await client.GetStringAsync($"/items/{seed.UntitledId}", Ct);
        Assert.Contains("<h1 id=\"item-title\" class=\"display-6 mb-2 text-break\">2. Bölüm</h1>", untitled, StringComparison.Ordinal);

        using var series = await client.GetAsync($"/items/{seed.SeriesId}", Ct);
        Assert.Equal(HttpStatusCode.Redirect, series.StatusCode);
        Assert.EndsWith($"/series/{seed.SeriesId}", series.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/series/{seed.PilotId}", Ct)).StatusCode);
    }

    /// <summary>İB 6.4b: izlenen bölümden sonra ana sayfada "Sıradaki" şeridi ve dizi sayfasında "Sıradaki bölüm" düğmesi.</summary>
    [Fact]
    public async Task Watching_an_episode_suggests_the_next_one_on_home_and_series_pages()
    {
        using var factory = new MediaManagerWebFactory();
        using var client = factory.CreateClient();
        var seed = await SeedAsync(factory);

        var fresh = await client.GetStringAsync($"/series/{seed.SeriesId}", Ct);
        Assert.Contains($"href=\"items/{seed.PilotId}\"", fresh, StringComparison.Ordinal);
        Assert.Contains("İzlemeye başla", fresh, StringComparison.Ordinal);
        Assert.DoesNotContain("Sıradaki", await client.GetStringAsync("/", Ct), StringComparison.Ordinal);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
            var data = new Domain.Playback.UserItemData(factory.TestUserId, seed.PilotId);
            data.ReportProgress(TimeSpan.FromMinutes(39), TimeSpan.FromMinutes(40), new Application.Playback.PlaybackOptions().ToThresholds(), DateTime.UtcNow);
            db.UserItemData.Add(data);
            await db.SaveChangesAsync(Ct);
        }

        var home = await client.GetStringAsync("/", Ct);
        Assert.Contains("id=\"shelf-next\"", home, StringComparison.Ordinal);
        Assert.Contains($"href=\"items/{seed.UntitledId}\"", home, StringComparison.Ordinal);
        Assert.Contains("S01 · B02", home, StringComparison.Ordinal);

        var series = await client.GetStringAsync($"/series/{seed.SeriesId}", Ct);
        Assert.Contains("Sıradaki bölüm", series, StringComparison.Ordinal);
        Assert.Contains("1/4 bölüm izlendi", series, StringComparison.Ordinal);
    }

    private static async Task<Seed> SeedAsync(MediaManagerWebFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediaDbContext>();
        var now = DateTime.UtcNow;
        var library = MediaLibrary.Create("Diziler", LibraryKind.TvShows, now);
        var folder = library.AddFolder(@"D:\Diziler", now);
        folder.UpdateStatus(SourceStatus.Online, now);
        var series = new Series(library.Id, "Dizi", 2015, now);
        var one = new Season(library.Id, series.Id, 1, now);
        var two = new Season(library.Id, series.Id, 2, now);
        var specials = new Season(library.Id, series.Id, Season.Specials, now);
        var pilot = new Episode(library.Id, series.Id, one.Id, 1, null, null, "Pilot", now);
        pilot.AddFile(folder.Id, @"Dizi\Season 01\Dizi S01E01.mkv", 1, now);
        var untitled = new Episode(library.Id, series.Id, one.Id, 2, null, null, null, now);
        untitled.AddFile(folder.Id, @"Dizi\Season 01\Dizi S01E02.mkv", 1, now);
        var later = new Episode(library.Id, series.Id, two.Id, 1, null, null, "İkinci Sezon", now);
        later.AddFile(folder.Id, @"Dizi\Season 02\Dizi S02E01.mkv", 1, now);
        var special = new Episode(library.Id, series.Id, specials.Id, 1, null, null, "Özel", now);
        special.AddFile(folder.Id, @"Dizi\Specials\Dizi S00E01.mkv", 1, now);
        db.MediaLibraries.Add(library);
        db.MediaItems.AddRange(series, one, two, specials, pilot, untitled, later, special);
        await db.SaveChangesAsync(Ct);
        return new Seed(library.Id, series.Id, pilot.Id, untitled.Id);
    }

    private sealed record Seed(Guid LibraryId, Guid SeriesId, Guid PilotId, Guid UntitledId);
}
