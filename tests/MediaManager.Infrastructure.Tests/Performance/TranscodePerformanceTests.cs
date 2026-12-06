using System.Diagnostics;
using MediaManager.Application.Abstractions;
using MediaManager.Infrastructure.FFmpeg;
using MediaManager.Infrastructure.Processes;
using MediaManager.Infrastructure.Streaming;
using MediaManager.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.Tests.Performance;

/// <summary>
/// Dönüştürme performansı (İB 11.1 elle metrikleri, Risks §2.1): uygulamanın kendi <see cref="HlsSessionManager"/>'ı ve FFmpeg argümanlarıyla
/// 1080p ve 4K HEVC 10-bit girdiler üzerinde ölçülür. Uzun sürdüğü ve GPU gerektirdiği için yalnızca <c>MM_SCALE_TESTS=1</c> ile çalışır.
/// Girdiler bir kez üretilir ve <c>%TEMP%\mm-perf-media</c> altında saklanır.
/// </summary>
public sealed class TranscodePerformanceTests : IDisposable
{
    private const int SampleCount = 5;
    private static readonly string MediaCache = Path.Combine(Path.GetTempPath(), "mm-perf-media");
    private readonly TemporaryDirectory _directory = new("mm-perf-hls-");
    private readonly WindowsJobObject _jobObject = new();
    private readonly List<(Guid Id, Guid Owner)> _started = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Transcoding_meets_the_start_seek_and_speed_goals()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MM_SCALE_TESTS") == "1", "MM_SCALE_TESTS=1 değil; dönüştürme ölçümü atlandı.");
        Assert.SkipUnless(FfmpegTestEnvironment.IsAvailable, FfmpegTestEnvironment.SkipReason);
        var hd = await InputAsync("hevc10-1080p.mkv", "1920x1080", TimeSpan.FromSeconds(180));
        var uhd = await InputAsync("hevc10-2160p.mkv", "3840x2160", TimeSpan.FromSeconds(120));
        using var manager = Manager();
        var output = TestContext.Current.TestOutputHelper!;
        var probeOwner = Guid.CreateVersion7();
        var probe = await manager.StartAsync(Request(probeOwner, hd, TimeSpan.Zero), Ct);
        _started.Add((probe.SessionId!.Value, probeOwner));
        output.WriteLine($"Kodlayıcı (ilk tercih): {probe.Video}");
        StopAll(manager);

        // Transcode başlatma: oynat isteğinden ilk segmentin (6 sn) hazır olmasına kadar.
        var starts = new List<double>();
        for (var i = 0; i < SampleCount; i++)
        {
            var owner = Guid.CreateVersion7();
            starts.Add(await TimeToFirstSegmentAsync(manager, Request(owner, hd, TimeSpan.Zero)));
            StopAll(manager);
        }

        // Sarma: oturum içinde ileri konuma atlama = aynı oturumu yeni başlangıçla değiştirme (oynatıcının yaptığı).
        var seeks = new List<double>();
        var seekOwner = Guid.CreateVersion7();
        var current = await StartAsync(manager, Request(seekOwner, hd, TimeSpan.Zero));
        Assert.NotNull(await manager.GetFileAsync(current, seekOwner, "seg_0.m4s", Ct));
        foreach (var position in new[] { 45, 120, 20, 150, 90 })
        {
            var watch = Stopwatch.StartNew();
            current = await StartAsync(manager, Request(seekOwner, hd, TimeSpan.FromSeconds(position)) with { ReplacesSessionId = current });
            Assert.NotNull(await manager.GetFileAsync(current, seekOwner, "seg_0.m4s", Ct));
            seeks.Add(watch.Elapsed.TotalSeconds);
        }

        StopAll(manager);

        // İki eşzamanlı 4K→1080p: 20 sn içinde üretilen medya süresi / gerçek süre.
        var owners = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() };
        var sessions = new List<Guid>();
        foreach (var owner in owners)
        {
            sessions.Add(await StartAsync(manager, Request(owner, uhd, TimeSpan.Zero)));
        }

        for (var i = 0; i < 2; i++)
        {
            Assert.NotNull(await manager.GetFileAsync(sessions[i], owners[i], "seg_0.m4s", Ct));
        }

        var window = TimeSpan.FromSeconds(20);
        var before = sessions.Select(Segments).ToList();
        var clock = Stopwatch.StartNew();
        long peakFfmpegBytes = 0;
        while (clock.Elapsed < window)
        {
            peakFfmpegBytes = Math.Max(peakFfmpegBytes, Process.GetProcessesByName("ffmpeg").Sum(process => process.WorkingSet64));
            await Task.Delay(500, Ct);
        }

        var speeds = sessions.Select((session, i) => (Segments(session) - before[i]) * 6.0 / clock.Elapsed.TotalSeconds).ToList();
        StopAll(manager);

        output.WriteLine($"Dönüştürme başlatma (1080p HEVC 10-bit → H.264, ilk segment): {Summary(starts)} (hedef < 5 sn)");
        output.WriteLine($"Sarma (yeni konumda ilk segment): {Summary(seeks)} (hedef < 4 sn)");
        output.WriteLine($"2 eşzamanlı 4K→1080p hızı: {string.Join(", ", speeds.Select(speed => $"{speed:0.0}×"))} (hedef ≥ 2×)");
        output.WriteLine($"FFmpeg süreçleri en yüksek bellek (2 dönüştürme): {peakFfmpegBytes / 1024 / 1024} MB");
        output.WriteLine($"Test süreci belleği (oturum yöneticisi dahil): {Process.GetCurrentProcess().WorkingSet64 / 1024 / 1024} MB");

        Assert.True(starts.Max() < 5, $"başlatma {starts.Max():0.00} sn");
        Assert.True(seeks.Max() < 4, $"sarma {seeks.Max():0.00} sn");
        Assert.All(speeds, speed => Assert.True(speed >= 2, $"hız {speed:0.0}×"));

        int Segments(Guid session) =>
            Directory.EnumerateFiles(_directory.Combine("Transcoding"), "seg_*.m4s", SearchOption.AllDirectories)
                .Count(file => file.Contains(session.ToString("N"), StringComparison.Ordinal));
    }

    public void Dispose()
    {
        _jobObject.Dispose();
        _directory.Dispose();
    }

    private async Task<double> TimeToFirstSegmentAsync(HlsSessionManager manager, StreamRequest request)
    {
        var watch = Stopwatch.StartNew();
        var id = await StartAsync(manager, request);
        Assert.NotNull(await manager.GetFileAsync(id, request.UserId, "index.m3u8", Ct));
        Assert.NotNull(await manager.GetFileAsync(id, request.UserId, "seg_0.m4s", Ct));
        return watch.Elapsed.TotalSeconds;
    }

    /// <summary>Oynatıcının HEVC 10-bit için istediği dönüşüm: 1080p H.264 8 Mbps, ses AAC stereo.</summary>
    private static StreamRequest Request(Guid owner, string path, TimeSpan start) =>
        new(owner, path, 0, "hevc", 1, true, start, null, new VideoTranscode(1080, 8_000));

    private static string Summary(List<double> values) =>
        $"ortanca {values.Order().ElementAt(values.Count / 2):0.00} sn, en kötü {values.Max():0.00} sn";

    private void StopAll(HlsSessionManager manager)
    {
        foreach (var (id, owner) in _started)
        {
            manager.Stop(id, owner);
        }

        _started.Clear();
    }

    private async Task<Guid> StartAsync(HlsSessionManager manager, StreamRequest request)
    {
        var id = (await manager.StartAsync(request, Ct)).SessionId!.Value;
        _started.Add((id, request.UserId));
        return id;
    }

    /// <summary>Sentetik HEVC 10-bit + 5.1 AAC girdi (NVENC ile hızlı üretilir; yoksa libx265).</summary>
    private static async Task<string> InputAsync(string name, string size, TimeSpan duration)
    {
        Directory.CreateDirectory(MediaCache);
        var path = Path.Combine(MediaCache, name);
        if (File.Exists(path))
        {
            return path;
        }

        var seconds = duration.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var encoder in new[] { new[] { "-c:v", "hevc_nvenc", "-profile:v", "main10", "-pix_fmt", "p010le", "-b:v", "20M" }, new[] { "-c:v", "libx265", "-preset", "ultrafast", "-pix_fmt", "yuv420p10le" } })
        {
            var start = new ProcessStartInfo(FfmpegTestEnvironment.FfmpegPath!) { UseShellExecute = false, RedirectStandardError = true };
            foreach (var argument in new[] { "-hide_banner", "-loglevel", "error", "-y", "-f", "lavfi", "-i", $"testsrc2=size={size}:rate=24:duration={seconds}",
                "-f", "lavfi", "-i", $"sine=frequency=440:sample_rate=48000:duration={seconds}", "-filter_complex", "[1:a]pan=5.1|c0=c0|c1=c0|c2=c0|c3=c0|c4=c0|c5=c0[a]",
                "-map", "0:v", "-map", "[a]" }.Concat(encoder).Concat(["-c:a", "aac", "-b:a", "384k", path]))
            {
                start.ArgumentList.Add(argument);
            }

            using var process = Process.Start(start)!;
            await process.StandardError.ReadToEndAsync(Ct);
            await process.WaitForExitAsync(Ct);
            if (process.ExitCode == 0)
            {
                return path;
            }
        }

        throw new InvalidOperationException($"Girdi üretilemedi: {name}");
    }

    private HlsSessionManager Manager()
    {
        var runner = new ProcessRunner(_jobObject);
        var environment = new FfmpegEnvironment(
            Options.Create(new FfmpegOptions { Directory = FfmpegTestEnvironment.Directory }), runner, NullLogger<FfmpegEnvironment>.Instance);
        var root = _directory.Path;
        var paths = new AppPaths(root, root, _directory.Combine("Cache"), root, _directory.Combine("Transcoding"), root, root);
        var options = new StreamingOptions { MinimumFreeDiskGigabytes = 0, MaxTranscodes = 2, MaxSessions = 6, MaxSessionsPerUser = 2 };
        return new HlsSessionManager(environment, runner, paths, TestOptions.Monitor(options), TimeProvider.System, NullLogger<HlsSessionManager>.Instance);
    }
}
