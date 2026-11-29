namespace MediaManager.Web.Hosting;

/// <summary>Seçilen port ve varsayılan porttan farklı olup olmadığı.</summary>
internal readonly record struct PortSelection(int Port, bool IsFallback);

/// <summary>
/// Dinlenecek portu seçer (P0 §5, ADR-0005): 11977, doluysa 12977, 13977, … 19977.
/// Saf mantıktır; portun boş olup olmadığı dışarıdan verilen fonksiyonla sorgulanır.
/// </summary>
internal static class PortSelector
{
    internal const int DefaultPort = 11977;
    internal const int FallbackStep = 1000;
    internal const int LastFallbackPort = 19977;

    /// <summary>Denenecek portlar, sırasıyla.</summary>
    internal static IEnumerable<int> Candidates()
    {
        for (var port = DefaultPort; port <= LastFallbackPort; port += FallbackStep)
        {
            yield return port;
        }
    }

    /// <exception cref="InvalidOperationException">Sabit port dolu veya hiçbir aday port boş değil.</exception>
    public static PortSelection Select(int? pinnedPort, Func<int, bool> isFree)
    {
        if (pinnedPort is { } pinned)
        {
            if (pinned is < 1 or > 65535)
            {
                throw new InvalidOperationException(
                    $"'{NetworkOptions.SectionName}:{nameof(NetworkOptions.Port)}' 1–65535 aralığında olmalıdır (verilen: {pinned}).");
            }

            return isFree(pinned)
                ? new PortSelection(pinned, IsFallback: false)
                : throw new InvalidOperationException(
                    $"Yapılandırmada sabitlenen port {pinned} kullanımda. Portu kullanan uygulamayı kapatın " +
                    $"veya '{NetworkOptions.SectionName}:{nameof(NetworkOptions.Port)}' ayarını değiştirin.");
        }

        foreach (var candidate in Candidates())
        {
            if (isFree(candidate))
            {
                return new PortSelection(candidate, IsFallback: candidate != DefaultPort);
            }
        }

        throw new InvalidOperationException(
            $"Boş port bulunamadı ({string.Join(", ", Candidates())} kullanımda). " +
            $"'{NetworkOptions.SectionName}:{nameof(NetworkOptions.Port)}' ile başka bir port sabitleyin.");
    }
}
