using MediaManager.Infrastructure.FFmpeg;

namespace MediaManager.Infrastructure.Tests.FFmpeg;

public sealed class FfmpegLocatorTests
{
    private static Func<string, bool> Existing(params string[] directories) =>
        file => directories.Any(directory =>
            string.Equals(Path.GetDirectoryName(file), directory, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void Configured_directory_is_used()
    {
        var paths = FfmpegLocator.Locate(@"D:\Tools\ffmpeg", pathVariable: null, Existing(@"D:\Tools\ffmpeg"));

        Assert.Equal(new FfmpegPaths(@"D:\Tools\ffmpeg\ffmpeg.exe", @"D:\Tools\ffmpeg\ffprobe.exe"), paths);
    }

    [Fact]
    public void Wrong_configured_directory_does_not_fall_back_to_path()
    {
        var paths = FfmpegLocator.Locate(@"D:\Yanlis", @"C:\FFmpeg\bin", Existing(@"C:\FFmpeg\bin"));

        Assert.Null(paths);
    }

    [Fact]
    public void First_matching_path_entry_wins()
    {
        var pathVariable = string.Join(';', @"C:\Windows", @"""C:\FFmpeg\bin""", @"E:\ffmpeg");

        var paths = FfmpegLocator.Locate(null, pathVariable, Existing(@"C:\FFmpeg\bin", @"E:\ffmpeg"));

        Assert.Equal(@"C:\FFmpeg\bin\ffmpeg.exe", paths?.Ffmpeg);
    }

    [Fact]
    public void Directory_with_only_ffmpeg_is_skipped()
    {
        Func<string, bool> onlyFfmpeg = file => file.EndsWith("ffmpeg.exe", StringComparison.OrdinalIgnoreCase);

        Assert.Null(FfmpegLocator.Locate(null, @"C:\FFmpeg\bin", onlyFfmpeg));
    }

    [Fact]
    public void Relative_path_entries_are_ignored()
    {
        Assert.Null(FfmpegLocator.Locate(null, @"tools;.\bin", _ => true));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Missing_path_variable_finds_nothing(string? pathVariable) =>
        Assert.Null(FfmpegLocator.Locate(null, pathVariable, _ => true));
}
