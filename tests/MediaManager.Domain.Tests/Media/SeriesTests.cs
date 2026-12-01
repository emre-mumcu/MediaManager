using MediaManager.Domain.Common;
using MediaManager.Domain.Media;

namespace MediaManager.Domain.Tests.Media;

/// <summary>Dizi, sezon ve bölüm kuralları (İB 6.4a, Database-Design §3.3).</summary>
public sealed class SeriesTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid LibraryId = Guid.CreateVersion7();

    [Fact]
    public void Season_and_episode_are_placed_in_their_series()
    {
        var series = new Series(LibraryId, "The Office", 2005, Now);
        var season = new Season(LibraryId, series.Id, 2, Now);
        var episode = new Episode(LibraryId, series.Id, season.Id, 3, 4, null, "  Bölüm Adı ", Now);

        Assert.Equal(("Office", MediaItemKind.Series), (series.SortTitle, series.Kind));
        Assert.Equal((series.Id, series.Id, 2, string.Empty), (season.ParentId!.Value, season.SeriesId!.Value, season.IndexNumber!.Value, season.Title));
        Assert.Equal((season.Id, series.Id, 3, 4, "Bölüm Adı"), (episode.ParentId!.Value, episode.SeriesId!.Value, episode.IndexNumber!.Value, episode.IndexNumberEnd!.Value, episode.Title));
    }

    [Fact]
    public void Air_date_episode_has_no_number_and_untitled_episode_is_allowed()
    {
        var episode = new Episode(LibraryId, Guid.CreateVersion7(), Guid.CreateVersion7(), null, null, new DateOnly(2024, 1, 15), null, Now);

        Assert.Equal((null, new DateOnly(2024, 1, 15), string.Empty), (episode.IndexNumber, episode.PremiereDate, episode.Title));
    }

    [Fact]
    public void Invalid_numbers_and_missing_identity_are_rejected()
    {
        var series = Guid.CreateVersion7();
        var season = Guid.CreateVersion7();

        Assert.Throws<DomainException>(() => new Episode(LibraryId, series, season, null, null, null, null, Now));
        Assert.Throws<DomainException>(() => new Episode(LibraryId, series, season, 3, 2, null, null, Now));
        Assert.Throws<DomainException>(() => new Episode(LibraryId, series, season, -1, null, null, null, Now));
        Assert.Throws<DomainException>(() => new Season(LibraryId, series, -1, Now));
        Assert.Throws<DomainException>(() => new Series(LibraryId, "  ", null, Now));
    }

    [Fact]
    public void Series_and_seasons_have_no_files()
    {
        var series = new Series(LibraryId, "Dizi", null, Now);
        var season = new Season(LibraryId, series.Id, 1, Now);

        Assert.Throws<DomainException>(() => series.AddFile(Guid.CreateVersion7(), "a.mkv", 1, Now));
        Assert.Throws<DomainException>(() => season.AddFile(Guid.CreateVersion7(), "a.mkv", 1, Now));
    }
}
