using MediaManager.Infrastructure.FFmpeg;
using MediaManager.Infrastructure.Processes;

namespace MediaManager.Infrastructure.Tests.FFmpeg;

public sealed class NvencFailureReasonTests
{
    [Fact]
    public void Driver_line_is_preferred_and_prefix_is_removed()
    {
        // Geliştirme makinesinde (sürücü 577.05, FFmpeg 9.0.2) gözlenen gerçek çıktı.
        const string stderr = """
            [h264_nvenc @ 000002b04219cd00] Driver does not support the required nvenc API version. Required: 13.1 Found: 13.0
            [h264_nvenc @ 000002b04219cd00] The minimum required Nvidia driver for nvenc is 610.00 or newer
            [vf#0:0 @ 000002b04420abc0] Error sending frames to consumers: Function not implemented
            """;

        var reason = FfmpegEnvironment.NvencFailureReason(new ProcessResult(-40, string.Empty, stderr, TimedOut: false));

        Assert.Equal("Driver does not support the required nvenc API version. Required: 13.1 Found: 13.0", reason);
    }

    [Fact]
    public void First_line_is_used_when_no_driver_message()
    {
        var reason = FfmpegEnvironment.NvencFailureReason(
            new ProcessResult(1, string.Empty, "[h264_nvenc @ 0] No capable devices found\nsonraki satır", TimedOut: false));

        Assert.Equal("No capable devices found", reason);
    }

    [Fact]
    public void Timeout_and_empty_output_have_readable_reasons()
    {
        Assert.Contains("zaman aşımı", FfmpegEnvironment.NvencFailureReason(new ProcessResult(-1, "", "", TimedOut: true)), StringComparison.Ordinal);
        Assert.Contains("-40", FfmpegEnvironment.NvencFailureReason(new ProcessResult(-40, "", "", TimedOut: false)), StringComparison.Ordinal);
    }

    [Fact]
    public void Overlong_reason_is_truncated()
    {
        var reason = FfmpegEnvironment.NvencFailureReason(new ProcessResult(1, "", new string('x', 1000), TimedOut: false));

        Assert.Equal(FfmpegEnvironment.MaxProblemLength, reason.Length);
    }
}
