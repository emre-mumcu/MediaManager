using System.Collections.Concurrent;

namespace MediaManager.Infrastructure.Jobs;

/// <summary>
/// Çalışan işlerin iptal belirteçleri (İB 9.5; singleton). İşçi her iş için uygulama kapanış belirtecine bağlı bir kaynak
/// açar; yönetici iptali yalnızca o işi durdurur.
/// </summary>
internal sealed class RunningJobs
{
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _running = new();

    /// <summary>İşi kaydeder; dönen kaynak iş bitince <see cref="Complete"/> ile bırakılır.</summary>
    public CancellationTokenSource Start(Guid jobId, CancellationToken stoppingToken)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        _running[jobId] = source;
        return source;
    }

    public void Complete(Guid jobId)
    {
        if (_running.TryRemove(jobId, out var source))
        {
            source.Dispose();
        }
    }

    /// <returns>İş şu an çalışmıyorsa <c>false</c>.</returns>
    public bool Cancel(Guid jobId)
    {
        if (!_running.TryGetValue(jobId, out var source))
        {
            return false;
        }

        try
        {
            source.Cancel();
            return true;
        }
        catch (ObjectDisposedException)
        {
            // İş tam bu sırada bitti.
            return false;
        }
    }
}
