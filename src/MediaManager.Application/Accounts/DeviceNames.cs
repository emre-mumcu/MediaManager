namespace MediaManager.Application.Accounts;

/// <summary>
/// User-Agent'tan okunabilir cihaz adı: "Edge · Windows", "Safari · iOS". Ürün adlarıdır, çevrilmez; tanınmayan parça
/// "?" olur. Yalnızca kullanıcıya bilgi içindir, güvenlik kararında kullanılmaz (User-Agent istemcinin beyanıdır).
/// </summary>
public static class DeviceNames
{
    private const string Unknown = "?";

    // Sıra önemlidir: Edge ve Opera "Chrome" içerir, Chrome "Safari" içerir.
    private static readonly (string Token, string Name)[] Browsers =
    [
        ("Edg/", "Edge"),
        ("OPR/", "Opera"),
        ("Firefox/", "Firefox"),
        ("FxiOS/", "Firefox"),
        ("CriOS/", "Chrome"),
        ("Chrome/", "Chrome"),
        ("Safari/", "Safari"),
    ];

    private static readonly (string Token, string Name)[] Systems =
    [
        ("Windows", "Windows"),
        ("Android", "Android"),
        ("iPhone", "iOS"),
        ("iPad", "iPadOS"),
        ("CrOS", "ChromeOS"),
        ("Mac OS X", "macOS"),
        ("Linux", "Linux"),
    ];

    public static string FromUserAgent(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return Unknown;
        }

        var browser = Browsers.FirstOrDefault(b => userAgent.Contains(b.Token, StringComparison.Ordinal)).Name ?? Unknown;
        var system = Systems.FirstOrDefault(s => userAgent.Contains(s.Token, StringComparison.Ordinal)).Name ?? Unknown;
        return $"{browser} · {system}";
    }
}
