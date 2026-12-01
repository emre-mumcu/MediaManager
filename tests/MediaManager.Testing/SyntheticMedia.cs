using System.Globalization;
using System.Text;
using MediaManager.Infrastructure.Processes;

namespace MediaManager.Testing;

/// <summary>Sentetik test medyası profilleri (Roadmap Phase 2, P0 §17).</summary>
public enum SyntheticProfile
{
    /// <summary>MP4, H.264 + AAC: tarayıcıda doğrudan oynatılır (Direct Play).</summary>
    Mp4H264Aac,

    /// <summary>MKV, H.264 + AC3: container ve ses dönüştürme gerektirir (Direct Stream).</summary>
    MkvH264Ac3,

    /// <summary>MKV, HEVC 10-bit + AAC + Türkçe SRT altyazı: video dönüştürme gerektirir (Transcode).</summary>
    MkvHevc10BitWithSubtitle,

    /// <summary>MKV, H.264 + iki ses parçası (tur varsayılan, eng).</summary>
    MkvMultiAudio,

    /// <summary>MP4; sürenin ilk yarısı tamamen siyah, ikinci yarısı renkli desen (kapak karesi seçimi testleri).</summary>
    BlackFirstHalf,

    /// <summary>MKV, HEVC 10-bit; BT.2020 + PQ (HDR10) olarak işaretli (kapak karesinde tone mapping testleri).</summary>
    Hdr10,

    /// <summary>MP4, H.264 + gömülü kapak görseli (<c>attached_pic</c> akışı, kırmızı 300×450).</summary>
    Mp4WithCover,
}

/// <summary>
/// FFmpeg'in <c>lavfi</c> kaynaklarıyla telifsiz, küçük (160×90, 10 fps) test videoları üretir.
/// Depoya video dosyası eklenmez; dosyalar test sırasında geçici dizinlerde üretilir (CLAUDE.md §7).
/// </summary>
public sealed class SyntheticMediaGenerator : IDisposable
{
    private const string Size = "160x90";
    private const string FrameRate = "10";

    private readonly string _ffmpegPath;
    private readonly WindowsJobObject _jobObject = new();
    private readonly ProcessRunner _runner;

    private SyntheticMediaGenerator(string ffmpegPath)
    {
        _ffmpegPath = ffmpegPath;
        _runner = new ProcessRunner(_jobObject);
    }

    /// <summary>FFmpeg bulunamazsa <c>null</c> döner; çağıran test kendini atlamalıdır.</summary>
    public static SyntheticMediaGenerator? TryCreate() =>
        FfmpegTestEnvironment.FfmpegPath is { } ffmpeg ? new SyntheticMediaGenerator(ffmpeg) : null;

    /// <summary>Profile uygun dosyayı üretir. Uzantı profile göre belirlenir; dönen değer dosyanın tam yoludur.</summary>
    public async Task<string> CreateAsync(
        SyntheticProfile profile,
        string directory,
        string fileNameWithoutExtension,
        TimeSpan duration,
        CancellationToken cancellationToken)
    {
        var extension = profile is SyntheticProfile.Mp4H264Aac or SyntheticProfile.BlackFirstHalf or SyntheticProfile.Mp4WithCover ? ".mp4" : ".mkv";
        var output = Path.Combine(directory, fileNameWithoutExtension + extension);
        var seconds = Seconds(duration);

        var arguments = new List<string> { "-hide_banner", "-nostdin", "-loglevel", "error", "-y" };
        switch (profile)
        {
            case SyntheticProfile.Mp4H264Aac:
                arguments.AddRange([.. TestPattern(seconds), .. Tone(seconds, 440), .. H264, "-c:a", "aac", "-b:a", "64k", "-movflags", "+faststart"]);
                break;

            case SyntheticProfile.MkvH264Ac3:
                arguments.AddRange([.. TestPattern(seconds), .. Tone(seconds, 440), .. H264, "-c:a", "ac3", "-b:a", "96k"]);
                break;

            case SyntheticProfile.MkvHevc10BitWithSubtitle:
                var subtitle = await WriteSubtitleAsync(directory, fileNameWithoutExtension, duration, cancellationToken);
                arguments.AddRange([
                    .. TestPattern(seconds), .. Tone(seconds, 440), "-i", subtitle,
                    "-map", "0:v", "-map", "1:a", "-map", "2:s",
                    "-c:v", "libx265", "-preset", "ultrafast", "-pix_fmt", "yuv420p10le", "-x265-params", "log-level=error",
                    "-c:a", "aac", "-b:a", "64k", "-c:s", "srt", "-metadata:s:s:0", "language=tur",
                ]);
                break;

            case SyntheticProfile.MkvMultiAudio:
                arguments.AddRange([
                    .. TestPattern(seconds), .. Tone(seconds, 440), .. Tone(seconds, 880),
                    "-map", "0:v", "-map", "1:a", "-map", "2:a", .. H264,
                    "-c:a", "aac", "-b:a", "64k",
                    "-metadata:s:a:0", "language=tur", "-metadata:s:a:1", "language=eng",
                    "-disposition:a:0", "default", "-disposition:a:1", "0",
                ]);
                break;

            case SyntheticProfile.BlackFirstHalf:
                var half = Seconds(duration / 2);
                arguments.AddRange([
                    "-f", "lavfi", "-i", $"color=c=black:s={Size}:r={FrameRate}:d={half}",
                    "-f", "lavfi", "-i", $"testsrc2=s={Size}:r={FrameRate}:d={half}",
                    .. Tone(seconds, 440),
                    "-filter_complex", "[0:v][1:v]concat=n=2:v=1:a=0[v]",
                    "-map", "[v]", "-map", "2:a", .. H264, "-c:a", "aac", "-b:a", "64k",
                ]);
                break;

            case SyntheticProfile.Hdr10:
                arguments.AddRange([
                    .. TestPattern(seconds), "-c:v", "libx265", "-preset", "ultrafast", "-pix_fmt", "yuv420p10le", "-x265-params", "log-level=error",
                    "-color_primaries", "bt2020", "-color_trc", "smpte2084", "-colorspace", "bt2020nc",
                ]);
                break;

            case SyntheticProfile.Mp4WithCover:
                arguments.AddRange([
                    .. TestPattern(seconds), "-f", "lavfi", "-i", "color=c=red:s=300x450:d=1",
                    "-map", "0:v", "-map", "1:v", "-c:v:0", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p",
                    "-c:v:1", "mjpeg", "-disposition:v:1", "attached_pic",
                ]);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(profile), profile, null);
        }

        arguments.Add(output);
        await RunAsync(arguments, cancellationToken);
        return output;
    }

    /// <summary>
    /// Yarıda kalmış bir kopyalamayı taklit eden bozuk MP4 üretir (Risks.md S11): meta veri (moov) dosyanın
    /// sonunda olacak şekilde (<c>faststart</c> olmadan) üretilir ve dosyanın son üçte ikisi kesilir.
    /// </summary>
    public async Task<string> CreateTruncatedAsync(string directory, string fileNameWithoutExtension, CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, fileNameWithoutExtension + ".mp4");
        var seconds = Seconds(TimeSpan.FromSeconds(5));
        await RunAsync(
            ["-hide_banner", "-nostdin", "-loglevel", "error", "-y", .. TestPattern(seconds), .. Tone(seconds, 440), .. H264, "-c:a", "aac", path],
            cancellationToken);

        await using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite);
        stream.SetLength(stream.Length / 3);
        return path;
    }

    public void Dispose() => _jobObject.Dispose();

    private static readonly string[] H264 = ["-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p"];

    private static string[] TestPattern(string seconds) =>
        ["-f", "lavfi", "-i", $"testsrc2=s={Size}:r={FrameRate}:d={seconds}"];

    private static string[] Tone(string seconds, int frequency) =>
        ["-f", "lavfi", "-i", $"sine=frequency={frequency.ToString(CultureInfo.InvariantCulture)}:sample_rate=48000:d={seconds}"];

    /// <summary>tr-TR'de ondalık ayırıcı virgüldür; FFmpeg nokta bekler.</summary>
    private static string Seconds(TimeSpan duration) => duration.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);

    private static async Task<string> WriteSubtitleAsync(string directory, string name, TimeSpan duration, CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, name + ".source.tr.srt");
        var end = TimeSpan.FromSeconds(Math.Min(3, duration.TotalSeconds));
        var content = $"1\n00:00:00,500 --> {end:hh\\:mm\\:ss\\,fff}\nMerhaba dünya, ışık ve şeker!\n";
        await File.WriteAllTextAsync(path, content, new UTF8Encoding(false), cancellationToken);
        return path;
    }

    private async Task RunAsync(IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        var result = await _runner.RunAsync(_ffmpegPath, arguments, TimeSpan.FromMinutes(2), cancellationToken);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Sentetik medya üretilemedi (çıkış {result.ExitCode}): {result.StandardError}");
        }
    }
}
