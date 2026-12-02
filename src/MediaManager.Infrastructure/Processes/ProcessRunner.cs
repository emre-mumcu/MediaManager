using System.Diagnostics;
using System.Text;

namespace MediaManager.Infrastructure.Processes;

/// <summary>Kısa süreli bir dış sürecin sonucu.</summary>
/// <param name="ExitCode">Zaman aşımında veya iptalde -1.</param>
/// <param name="StandardOutput">Standart çıktı (en fazla <see cref="ProcessRunner.MaxCapturedCharacters"/> karakter).</param>
/// <param name="StandardError">Standart hata (en fazla <see cref="ProcessRunner.MaxCapturedCharacters"/> karakter).</param>
/// <param name="TimedOut">Süreç zaman aşımı nedeniyle sonlandırıldı.</param>
internal sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError, bool TimedOut)
{
    public bool Succeeded => !TimedOut && ExitCode == 0;
}

/// <summary>
/// FFmpeg/FFprobe gibi dış süreçleri güvenli çalıştırır:
/// argümanlar tek tek verilir (komut satırı enjeksiyonu yok), çıktı sınırlı tutulur,
/// zaman aşımı ve iptalde süreç ağacı sonlandırılır, süreç Windows Job Object'e atanır (ADR-0019).
/// </summary>
internal sealed class ProcessRunner(WindowsJobObject jobObject)
{
    /// <summary>Her akış için saklanan en fazla karakter; fazlası atılır.</summary>
    internal const int MaxCapturedCharacters = 64 * 1024;

    public async Task<ProcessResult> RunAsync(
        string executablePath,
        IEnumerable<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        string? workingDirectory = null)
    {
        var startInfo = new ProcessStartInfo(executablePath)
        {
            WorkingDirectory = workingDirectory ?? string.Empty,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        var output = new BoundedBuffer();
        var error = new BoundedBuffer();
        process.OutputDataReceived += (_, e) => output.AppendLine(e.Data);
        process.ErrorDataReceived += (_, e) => error.AppendLine(e.Data);

        process.Start();
        try
        {
            jobObject.Assign(process);
        }
        catch
        {
            Kill(process);
            throw;
        }

        // FFmpeg standart girdiden komut okuyabilir; kapalı girdi beklemeyi önler.
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        try
        {
            await process.WaitForExitAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            await process.WaitForExitAsync(CancellationToken.None);
            cancellationToken.ThrowIfCancellationRequested();
            return new ProcessResult(-1, output.ToString(), error.ToString(), TimedOut: true);
        }

        return new ProcessResult(process.ExitCode, output.ToString(), error.ToString(), TimedOut: false);
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Süreç zaten sonlanmış.
        }
    }

    private sealed class BoundedBuffer
    {
        private readonly StringBuilder _builder = new();
        private readonly Lock _lock = new();

        public void AppendLine(string? line)
        {
            if (line is null)
            {
                return;
            }

            lock (_lock)
            {
                var remaining = MaxCapturedCharacters - _builder.Length;
                if (remaining > 0)
                {
                    _builder.AppendLine(line.Length <= remaining ? line : line[..remaining]);
                }
            }
        }

        public override string ToString()
        {
            lock (_lock)
            {
                return _builder.ToString();
            }
        }
    }
}
