using System.Diagnostics;
using MediaManager.Infrastructure.Processes;

namespace MediaManager.Infrastructure.Tests.Processes;

public sealed class ProcessRunnerTests : IDisposable
{
    private static readonly string Cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
    private static readonly string Ping = Path.Combine(Environment.SystemDirectory, "PING.EXE");

    private readonly WindowsJobObject _jobObject = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Captures_output_and_exit_code()
    {
        var result = await new ProcessRunner(_jobObject).RunAsync(Cmd, ["/c", "echo merhaba& exit 3"], TimeSpan.FromSeconds(10), Ct);

        Assert.Equal(3, result.ExitCode);
        Assert.False(result.Succeeded);
        Assert.Contains("merhaba", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Arguments_are_passed_without_shell_interpretation()
    {
        // ArgumentList kullanıldığı için tek argüman içindeki boşluk ve & bölünmez; ping onu tek bir
        // (çözülemeyen) hedef adı olarak görür. Kabuk yorumlasaydı "echo" ayrı bir satıra yalnızca "enjekte" yazardı.
        var result = await new ProcessRunner(_jobObject).RunAsync(
            Ping, ["-n", "1", "127.0.0.1 & echo enjekte"], TimeSpan.FromSeconds(10), Ct);

        var lines = result.StandardOutput.Split(["\r\n", "\n"], StringSplitOptions.TrimEntries);
        Assert.DoesNotContain("enjekte", lines);
        Assert.NotEqual(0, result.ExitCode);
    }

    [Fact]
    public async Task Long_running_process_is_killed_on_timeout()
    {
        var stopwatch = Stopwatch.StartNew();

        var result = await new ProcessRunner(_jobObject).RunAsync(Ping, ["-n", "30", "127.0.0.1"], TimeSpan.FromMilliseconds(500), Ct);

        Assert.True(result.TimedOut);
        Assert.Equal(-1, result.ExitCode);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Süre: {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task Cancellation_kills_process_and_throws()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cancellation.CancelAfter(300);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new ProcessRunner(_jobObject).RunAsync(Ping, ["-n", "30", "127.0.0.1"], TimeSpan.FromSeconds(30), cancellation.Token));
    }

    public void Dispose() => _jobObject.Dispose();
}
