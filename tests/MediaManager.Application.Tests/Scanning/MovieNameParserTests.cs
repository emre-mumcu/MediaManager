using MediaManager.Application.Scanning;
using MediaManager.Application.Scanning.Naming;

namespace MediaManager.Application.Tests.Scanning;

public sealed class MovieNameParserTests
{
    [Theory]
    [InlineData("Babam ve Oğlum (2005).mkv", "Babam ve Oğlum", 2005)]
    [InlineData(@"Babam ve Oğlum (2005)\Babam ve Oğlum (2005).mkv", "Babam ve Oğlum", 2005)]
    [InlineData("The Matrix [1999].mp4", "The Matrix", 1999)]
    [InlineData("The.Matrix.1999.1080p.BluRay.x264.mkv", "The Matrix", 1999)]
    [InlineData("Inception_2010_720p.mkv", "Inception", 2010)]
    [InlineData("Blade Runner 2049 (2017).mkv", "Blade Runner 2049", 2017)]
    [InlineData("Blade.Runner.2049.2017.1080p.mkv", "Blade Runner 2049", 2017)]
    [InlineData("Wonder Woman 1984 (2020).mkv", "Wonder Woman 1984", 2020)]
    [InlineData("1917.2019.1080p.WEB-DL.mkv", "1917", 2019)]
    [InlineData("2001 A Space Odyssey (1968).mkv", "2001 A Space Odyssey", 1968)]
    [InlineData("Ölümlü Dünya - 2018.mkv", "Ölümlü Dünya", 2018)]
    [InlineData(@"Filmler\Eşkıya (1996)\esk.avi", "Eşkıya", 1996)]
    public void Title_and_year_are_extracted(string path, string expectedTitle, int expectedYear)
    {
        var parsed = MovieNameParser.Parse(path);

        Assert.Equal(new ParsedName(expectedTitle, expectedYear), parsed);
    }

    [Theory]
    [InlineData("tatil videosu.mkv", "tatil videosu")]
    [InlineData("Doğum.Günü.Partisi.mp4", "Doğum Günü Partisi")]
    [InlineData("VID_1234.mp4", "VID 1234")]
    [InlineData("1984.mp4", "1984")]
    [InlineData("Film (1850).mkv", "Film (1850)")]
    public void Names_without_plausible_year_are_not_recognized(string path, string expectedTitle)
    {
        var parsed = MovieNameParser.Parse(path);

        Assert.Null(parsed.Year);
        Assert.Equal(expectedTitle, parsed.Title);
    }

    [Theory]
    [InlineData("film.MKV", true)]
    [InlineData("film.mp4", true)]
    [InlineData("film.m2ts", true)]
    [InlineData("film.srt", false)]
    [InlineData("poster.jpg", false)]
    [InlineData("film.nfo", false)]
    [InlineData("film", false)]
    public void Video_extensions_are_recognized(string path, bool expected) =>
        Assert.Equal(expected, VideoFileExtensions.IsVideo(path));
}
