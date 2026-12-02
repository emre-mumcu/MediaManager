using MediaManager.Application.Playback;
using MediaManager.Testing;

namespace MediaManager.Application.Tests.Playback;

/// <summary>Aktif yayın kaydı (İB 7.8): başlangıç, ilerleme raporuyla canlı tutma, 60 sn sessizlikte düşme.</summary>
public sealed class PlaybackMonitorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Playback_stays_active_while_progress_arrives_and_expires_after_silence()
    {
        var clock = new FixedTimeProvider(Now);
        var monitor = new PlaybackMonitor(clock);
        var (user, item, file) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var decision = new PlaybackDecision(PlaybackMethod.Transcode, [PlaybackReason.VideoCodecNotSupported], 0, 1, true);

        monitor.Started(user, item, file, decision, "Nvenc");
        monitor.Touch(Guid.CreateVersion7(), file);
        clock.Now = Now.AddSeconds(50);
        monitor.Touch(user, file);
        clock.Now = Now.AddSeconds(100);

        var active = Assert.Single(monitor.Active());
        Assert.Equal((item, PlaybackMethod.Transcode, "Nvenc", Now, Now.AddSeconds(50)), (active.ItemId, active.Method, active.Video, active.StartedAt, active.LastSeen));

        clock.Now = Now.AddSeconds(111);
        Assert.Empty(monitor.Active());
        monitor.Touch(user, file);
        Assert.Empty(monitor.Active());
    }

    [Fact]
    public void Starting_the_same_file_again_replaces_the_entry()
    {
        var clock = new FixedTimeProvider(Now);
        var monitor = new PlaybackMonitor(clock);
        var (user, item, file) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());

        monitor.Started(user, item, file, new PlaybackDecision(PlaybackMethod.DirectPlay, [], 0, 1, false), null);
        clock.Now = Now.AddSeconds(5);
        monitor.Started(user, item, file, new PlaybackDecision(PlaybackMethod.Transcode, [PlaybackReason.BitrateAboveLimit], 0, 1, false), "Libx264");

        Assert.Equal((PlaybackMethod.Transcode, Now.AddSeconds(5)), (Assert.Single(monitor.Active()).Method, monitor.Active()[0].StartedAt));
    }
}
