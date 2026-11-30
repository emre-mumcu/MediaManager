using MediaManager.Application.Abstractions;
using MediaManager.Domain.Libraries;

namespace MediaManager.Application.Libraries;

/// <summary>
/// Klasör yoklaması zaman aşımıyla (Architecture §6.2): UNC yolları işletim sistemi zaman aşımına kadar takılabilir; yanıt
/// gelmezse klasör çevrimdışı sayılır. Takılan yoklama arka planda biter, sonucu yok sayılır.
/// </summary>
internal static class SourceProbe
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    public static async Task<SourceStatus> ProbeAsync(
        IMediaFileSystem fileSystem, string path, TimeSpan timeout, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        try
        {
            return await Task.Run(() => fileSystem.ProbeFolder(path), cancellationToken).WaitAsync(timeout, timeProvider, cancellationToken);
        }
        catch (TimeoutException)
        {
            return SourceStatus.Offline;
        }
    }
}
