using System.Globalization;

namespace MediaManager.Application.Accounts;

/// <summary>
/// Hassas işlemlerde yeniden kimlik doğrulama kuralı (Architecture §5.4): oturumdaki kimlik doğrulama zamanı son 10 dakika
/// içinde değilse kullanıcı parolasını (ve 2FA kodunu) yeniden girer. Zaman, kimlik çerezindeki Unix saniye değeridir.
/// </summary>
public static class RecentAuthentication
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    /// <summary>Saat farklarına karşı küçük bir pay; gelecekteki daha büyük değerler geçersiz sayılır.</summary>
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(1);

    public static bool IsRecent(string? authenticatedAtClaim, DateTimeOffset now)
    {
        if (!long.TryParse(authenticatedAtClaim, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            return false;
        }

        var elapsed = now - DateTimeOffset.FromUnixTimeSeconds(seconds);
        return elapsed < Window && elapsed > -ClockSkew;
    }
}
