using MediaManager.Application.Abstractions;
using MediaManager.Infrastructure.FFmpeg;
using MediaManager.Infrastructure.Processes;
using MediaManager.Infrastructure.Streaming;
using MediaManager.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediaManager.Infrastructure.Tests.Streaming;

/// <summary>HLS oturumları (İB 7.4, ADR-0019): gerçek FFmpeg ile remux, sahiplik, dosya adı kalıbı, sınırlar ve temizlik.</summary>
public sealed class HlsSessionManagerTests : IDisposable
{
    private static readonly Guid Owner = Guid.CreateVersion7();
    private readonly TemporaryDirectory _directory = new("mm-hls-");
    private readonly WindowsJobObject _jobObject = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Mkv_is_remuxed_to_fmp4_hls_and_served_only_to_its_owner()
    {
        using var generator = SyntheticMediaGenerator.TryCreate();
        Assert.SkipWhen(generator is null, FfmpegTestEnvironment.SkipReason);
        var video = await generator.CreateAsync(SyntheticProfile.MkvH264Ac3, _directory.Path, "film", TimeSpan.FromSeconds(20), Ct);
        using var manager = Manager();

        var started = await manager.StartAsync(Request(video, TimeSpan.FromSeconds(5)), Ct);
        var id = Assert.NotNull(started.SessionId);

        var playlist = await manager.GetFileAsync(id, Owner, "index.m3u8", Ct);
        Assert.NotNull(playlist);
        Assert.NotNull(await manager.GetFileAsync(id, Owner, "init.mp4", Ct));
        Assert.NotNull(await manager.GetFileAsync(id, Owner, "seg_0.m4s", Ct));
        var text = await File.ReadAllTextAsync(playlist, Ct);
        Assert.Contains("#EXT-X-MAP:URI=\"init.mp4\"", text, StringComparison.Ordinal);
        Assert.Contains("seg_0.m4s", text, StringComparison.Ordinal);

        Assert.Null(await manager.GetFileAsync(id, Guid.CreateVersion7(), "index.m3u8", Ct));
        Assert.Null(await manager.GetFileAsync(id, Owner, @"..\..\secret.txt", Ct));
        Assert.Null(await manager.GetFileAsync(id, Owner, "film.mkv", Ct));
        Assert.False(manager.Touch(id, Guid.CreateVersion7()));
        Assert.True(manager.Touch(id, Owner));

        var directory = Path.GetDirectoryName(playlist)!;
        manager.Stop(id, Owner);
        Assert.Null(await manager.GetFileAsync(id, Owner, "index.m3u8", Ct));
        await WaitUntilAsync(() => !Directory.Exists(directory));
    }

    [Fact]
    public void Arguments_copy_video_convert_audio_and_tag_hevc()
    {
        using var manager = Manager();
        var request = Request(@"D:\Filmler\Film.mkv", TimeSpan.FromSeconds(90.5)) with { VideoCodec = "hevc", AudioStreamIndex = 2, TranscodeAudio = true };

        var arguments = string.Join(' ', manager.Arguments(request));

        Assert.Contains("-ss 90.5 -i D:\\Filmler\\Film.mkv -map 0:0 -map 0:2 -c:v copy -tag:v hvc1 -c:a aac -ac 2", arguments, StringComparison.Ordinal);
        Assert.Contains("-hls_segment_type fmp4", arguments, StringComparison.Ordinal);
        Assert.Contains("-hls_flags temp_file+independent_segments", arguments, StringComparison.Ordinal);
        Assert.DoesNotContain("-ss", string.Join(' ', manager.Arguments(request with { Start = TimeSpan.Zero, VideoCodec = "h264" })), StringComparison.Ordinal);
        Assert.Contains("-c:a copy", string.Join(' ', manager.Arguments(request with { TranscodeAudio = false })), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Limits_replace_old_sessions_and_reject_when_busy()
    {
        Assert.SkipUnless(FfmpegTestEnvironment.IsAvailable, FfmpegTestEnvironment.SkipReason);
        using var manager = Manager(new StreamingOptions { MaxSessions = 2, MaxSessionsPerUser = 1 });
        var missing = _directory.Combine("yok.mkv");

        var first = (await manager.StartAsync(Request(missing, TimeSpan.Zero), Ct)).SessionId!.Value;
        var second = (await manager.StartAsync(Request(missing, TimeSpan.Zero), Ct)).SessionId!.Value;
        Assert.False(manager.Touch(first, Owner));
        Assert.True(manager.Touch(second, Owner));

        var other = Guid.CreateVersion7();
        Assert.NotNull((await manager.StartAsync(Request(missing, TimeSpan.Zero) with { UserId = other }, Ct)).SessionId);
        Assert.Equal(StreamStartError.Busy, (await manager.StartAsync(Request(missing, TimeSpan.Zero) with { UserId = Guid.CreateVersion7() }, Ct)).Error);

        var replaced = await manager.StartAsync(Request(missing, TimeSpan.Zero) with { ReplacesSessionId = second }, Ct);
        Assert.NotNull(replaced.SessionId);
        Assert.False(manager.Touch(second, Owner));
    }

    [Fact]
    public async Task Silent_sessions_are_swept_and_leftovers_deleted()
    {
        Assert.SkipUnless(FfmpegTestEnvironment.IsAvailable, FfmpegTestEnvironment.SkipReason);
        var clock = new FixedTimeProvider(DateTimeOffset.UtcNow);
        var leftover = Directory.CreateDirectory(Path.Combine(_directory.Combine("Transcoding"), "eski")).FullName;
        using var manager = Manager(time: clock);
        manager.DeleteLeftovers();
        Assert.False(Directory.Exists(leftover));

        var id = (await manager.StartAsync(Request(_directory.Combine("yok.mkv"), TimeSpan.Zero), Ct)).SessionId!.Value;
        clock.Now = clock.Now.AddSeconds(30);
        manager.Sweep();
        Assert.True(manager.Touch(id, Owner));
        clock.Now = clock.Now.AddSeconds(61);
        manager.Sweep();
        Assert.Equal(0, manager.ActiveCount);
    }

    public void Dispose()
    {
        _jobObject.Dispose();
        _directory.Dispose();
    }

    private static StreamRequest Request(string path, TimeSpan start) => new(Owner, path, 0, "h264", 1, true, start, null);

    private HlsSessionManager Manager(StreamingOptions? options = null, TimeProvider? time = null)
    {
        var runner = new ProcessRunner(_jobObject);
        var environment = new FfmpegEnvironment(
            Options.Create(new FfmpegOptions { Directory = FfmpegTestEnvironment.Directory }), runner, NullLogger<FfmpegEnvironment>.Instance);
        var root = _directory.Path;
        var paths = new AppPaths(root, root, _directory.Combine("Cache"), root, _directory.Combine("Transcoding"), root, root);
        return new HlsSessionManager(environment, runner, paths, Options.Create(options ?? new StreamingOptions { MinimumFreeDiskGigabytes = 0 }),
            time ?? TimeProvider.System, NullLogger<HlsSessionManager>.Instance);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(100, Ct);
        }

        Assert.True(condition());
    }
}
