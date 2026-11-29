using MediaManager.Infrastructure.FFmpeg;

namespace MediaManager.Infrastructure.Tests.FFmpeg;

public sealed class FfmpegVersionTests
{
    [Theory]
    [InlineData("ffmpeg version 9.0.2-full_build-www.gyan.dev Copyright (c) 2000-2026 the FFmpeg developers", "9.0.2-full_build-www.gyan.dev", "9.0.2")]
    [InlineData("ffmpeg version 7.1 Copyright (c) 2000-2024", "7.1", "7.1")]
    [InlineData("ffmpeg version n7.0.2-6-g7e69129d2f Copyright", "n7.0.2-6-g7e69129d2f", "7.0.2")]
    [InlineData("ffmpeg version 6.1.1-3ubuntu5 Copyright", "6.1.1-3ubuntu5", "6.1.1")]
    public void Release_versions_are_parsed(string output, string expectedText, string expectedNumber)
    {
        var (text, number) = FfmpegVersion.Parse(output + "\nbuilt with gcc 14\nconfiguration: --enable-gpl");

        Assert.Equal(expectedText, text);
        Assert.Equal(Version.Parse(expectedNumber), number);
    }

    [Fact]
    public void Git_builds_have_text_but_no_number()
    {
        var (text, number) = FfmpegVersion.Parse("ffmpeg version N-118000-g1a2b3c4d5e-20260101 Copyright");

        Assert.Equal("N-118000-g1a2b3c4d5e-20260101", text);
        Assert.Null(number);
    }

    [Theory]
    [InlineData("")]
    [InlineData("'ffmpeg' is not recognized as an internal or external command")]
    public void Unrelated_output_is_not_parsed(string output) =>
        Assert.Equal((null, null), FfmpegVersion.Parse(output));

    [Fact]
    public void Minimum_supported_version_is_seven() =>
        Assert.Equal(new Version(7, 0), FfmpegVersion.Minimum);
}
