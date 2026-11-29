namespace MediaManager.Application.Users;

/// <summary>Hesap sınırları (Architecture §5.1). Hem doğrulamada hem arayüz mesajlarında aynı değerler kullanılır.</summary>
public static class AccountLimits
{
    public const int MaxUserNameLength = 64;
    public const int MaxDisplayNameLength = 100;

    /// <summary>NIST 800-63B: uzunluk yeterli, kompozisyon kuralı yok; yaygın parola listesi kullanılmaz (kullanıcı kararı).</summary>
    public const int MinimumPasswordLength = 10;

    /// <summary>Bu kadar hatalı denemede hesap kilitlenir (Architecture §5.1).</summary>
    public const int MaxFailedAccessAttempts = 5;

    public const int LockoutMinutes = 15;
}
