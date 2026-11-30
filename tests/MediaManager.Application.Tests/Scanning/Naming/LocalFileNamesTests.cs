using MediaManager.Application.Scanning.Naming;
using MediaManager.Domain.Artworks;

namespace MediaManager.Application.Tests.Scanning.Naming;

/// <summary>Yerel görsel ve NFO adları (İB 6.2; P0 §6: <c>poster.jpg</c>, <c>backdrop.jpg</c>, <c>folder.jpg</c>, Kodi/Jellyfin NFO).</summary>
public sealed class LocalFileNamesTests
{
    private static readonly string[] Videos = ["Film (2010)", "Film (2010) - 4K"];

    [Theory]
    [InlineData("poster.jpg", ArtworkType.Poster)]
    [InlineData("folder.jpg", ArtworkType.Poster)]
    [InlineData("cover.png", ArtworkType.Poster)]
    [InlineData("Poster.JPG", ArtworkType.Poster)]
    [InlineData("show.jpg", ArtworkType.Poster)]
    [InlineData("backdrop.jpg", ArtworkType.Backdrop)]
    [InlineData("fanart.jpg", ArtworkType.Backdrop)]
    [InlineData("background.webp", ArtworkType.Backdrop)]
    [InlineData("landscape.jpg", ArtworkType.Thumb)]
    [InlineData("thumb.jpeg", ArtworkType.Thumb)]
    public void Folder_images_belong_to_the_whole_folder(string fileName, ArtworkType expected) =>
        Assert.Equal(new LocalArtwork(expected, null, null), LocalFileNames.ClassifyImage(fileName, Videos));

    [Theory]
    [InlineData("Film (2010)-poster.jpg", "Film (2010)", ArtworkType.Poster)]
    [InlineData("Film (2010) - 4K-fanart.jpg", "Film (2010) - 4K", ArtworkType.Backdrop)]
    [InlineData("Film (2010).jpg", "Film (2010)", ArtworkType.Thumb)]
    public void Images_named_after_a_video_belong_to_that_video(string fileName, string video, ArtworkType expected) =>
        Assert.Equal(new LocalArtwork(expected, video, null), LocalFileNames.ClassifyImage(fileName, Videos));

    [Theory]
    [InlineData("season01-poster.jpg", 1, ArtworkType.Poster)]
    [InlineData("season1-poster.jpg", 1, ArtworkType.Poster)]
    [InlineData("season10-fanart.jpg", 10, ArtworkType.Backdrop)]
    [InlineData("season-specials-poster.jpg", 0, ArtworkType.Poster)]
    [InlineData("seasonspecials-landscape.png", 0, ArtworkType.Thumb)]
    public void Season_images_carry_the_season_number(string fileName, int season, ArtworkType expected) =>
        Assert.Equal(new LocalArtwork(expected, null, season), LocalFileNames.ClassifyImage(fileName, Videos));

    [Theory]
    [InlineData("logo.png")]
    [InlineData("banner.jpg")]
    [InlineData("season-all-poster.jpg")]
    [InlineData("random.jpg")]
    [InlineData("poster.gif")]
    [InlineData("poster.nfo")]
    public void Unsupported_or_unknown_images_are_ignored(string fileName) =>
        Assert.Null(LocalFileNames.ClassifyImage(fileName, Videos));

    [Theory]
    [InlineData("movie.nfo", NfoScope.Movie, null)]
    [InlineData("tvshow.nfo", NfoScope.Series, null)]
    [InlineData("season.NFO", NfoScope.Season, null)]
    [InlineData("Film (2010).nfo", NfoScope.Item, "Film (2010)")]
    [InlineData("Show S01E01.nfo", NfoScope.Item, "Show S01E01")]
    public void Nfo_files_are_classified_by_scope(string fileName, NfoScope scope, string? video) =>
        Assert.Equal(new LocalNfo(scope, video), LocalFileNames.ClassifyNfo(fileName));

    [Fact]
    public void Non_nfo_files_are_not_nfo() => Assert.Null(LocalFileNames.ClassifyNfo("movie.xml"));
}
