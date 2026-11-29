using System.Diagnostics;
using MediaManager.Infrastructure.Processes;

namespace MediaManager.Infrastructure.Tests.Processes;

/// <summary>ADR-0019: Job Object kapandığında (ör. sunucu çöktüğünde) atanmış süreçler sonlanır.</summary>
public sealed class WindowsJobObjectTests
{
    [Fact]
    public async Task Assigned_process_is_terminated_when_job_handle_closes()
    {
        var job = new WindowsJobObject();
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 60 127.0.0.1")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;

        try
        {
            job.Assign(process);
            Assert.False(process.HasExited);

            job.Dispose();

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            await process.WaitForExitAsync(timeout.Token);

            Assert.True(process.HasExited);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
    }
}
