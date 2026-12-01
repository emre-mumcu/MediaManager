using System.Diagnostics;
using System.Text;
using MediaManager.Infrastructure.FFmpeg;
using MediaManager.Infrastructure.Processes;
using MediaManager.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.Tests.FFmpeg;

/// <summary>Gerçek FFmpeg ile WebVTT çevirisi (İB 7.3): gömülü SRT ve Windows-1254 harici SRT. FFmpeg yoksa atlanır.</summary>
public sealed class FfmpegSubtitleConverterTests : IDisposable
{
    private const string Srt = "1\n00:00:01,000 --> 00:00:02,500\nŞükrü ığdır'a gitti.\n\n2\n00:00:03,000 --> 00:00:04,000\n<i>İkinci satır</i>\n";

    private readonly TemporaryDirectory _directory = new("mm-subs-");
    private readonly WindowsJobObject _jobObject = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    static FfmpegSubtitleConverterTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    [Fact]
    public async Task Windows_1254_external_subtitle_is_read_with_the_fallback_encoding()
    {
        Assert.SkipUnless(FfmpegTestEnvironment.IsAvailable, FfmpegTestEnvironment.SkipReason);
        var source = _directory.Combine("Film.tr.srt");
        await File.WriteAllBytesAsync(source, Encoding.GetEncoding(1254).GetBytes(Srt), Ct);
        Assert.False(await FfmpegSubtitleConverter.IsUtf8Async(source, Ct));

        var output = _directory.Combine("x.vtt");
        Assert.True(await Converter().ConvertAsync(source, null, output, Ct));

        var vtt = await File.ReadAllTextAsync(output, Encoding.UTF8, Ct);
        Assert.StartsWith("WEBVTT", vtt, StringComparison.Ordinal);
        Assert.Contains("00:01.000 --> 00:02.500", vtt, StringComparison.Ordinal);
        Assert.Contains("Şükrü ığdır'a gitti.", vtt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Embedded_subtitle_stream_is_extracted()
    {
        Assert.SkipUnless(FfmpegTestEnvironment.IsAvailable, FfmpegTestEnvironment.SkipReason);
        var srt = _directory.Combine("kaynak.srt");
        await File.WriteAllTextAsync(srt, Srt, new UTF8Encoding(false), Ct);
        var video = _directory.Combine("film.mkv");
        await RunFfmpegAsync("-f", "lavfi", "-i", "color=c=blue:s=320x240:d=5", "-i", srt, "-map", "0:v", "-map", "1:s", "-c:v", "libx264", "-preset", "ultrafast", "-c:s", "srt", video);

        var output = _directory.Combine("e1.vtt");
        Assert.True(await Converter().ConvertAsync(video, 1, output, Ct));

        var vtt = await File.ReadAllTextAsync(output, Encoding.UTF8, Ct);
        Assert.Contains("Şükrü ığdır'a gitti.", vtt, StringComparison.Ordinal);
        Assert.Contains("İkinci satır", vtt, StringComparison.Ordinal);
        Assert.False(await Converter().ConvertAsync(video, 0, _directory.Combine("video.vtt"), Ct));
    }

    [Fact]
    public async Task Utf8_detection_accepts_bom_and_valid_utf8()
    {
        var plain = _directory.Combine("a.srt");
        await File.WriteAllTextAsync(plain, Srt, new UTF8Encoding(false), Ct);
        var bom = _directory.Combine("b.srt");
        await File.WriteAllBytesAsync(bom, [0xFF, 0xFE, 0x41, 0x00], Ct);

        Assert.True(await FfmpegSubtitleConverter.IsUtf8Async(plain, Ct));
        Assert.True(await FfmpegSubtitleConverter.IsUtf8Async(bom, Ct));
    }

    public void Dispose()
    {
        _jobObject.Dispose();
        _directory.Dispose();
    }

    private FfmpegSubtitleConverter Converter()
    {
        var runner = new ProcessRunner(_jobObject);
        var environment = new FfmpegEnvironment(
            Options.Create(new FfmpegOptions { Directory = FfmpegTestEnvironment.Directory }), runner, NullLogger<FfmpegEnvironment>.Instance);
        return new FfmpegSubtitleConverter(environment, runner, Options.Create(new SubtitleOptions()), NullLogger<FfmpegSubtitleConverter>.Instance);
    }

    private static async Task RunFfmpegAsync(params string[] arguments)
    {
        var start = new ProcessStartInfo(FfmpegTestEnvironment.FfmpegPath!) { RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in new[] { "-hide_banner", "-loglevel", "error", "-y" }.Concat(arguments))
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var error = await process.StandardError.ReadToEndAsync(Ct);
        await process.WaitForExitAsync(Ct);
        Assert.True(process.ExitCode == 0, error);
    }
}
