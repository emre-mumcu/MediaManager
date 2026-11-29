namespace MediaManager.Domain.Accounts;

/// <summary>
/// Sunucu tarafı oturum (ADR-0014, Database-Design §3.1). Kimlik çerezi oturumun kimliğini taşır; her istekte oturumun
/// iptal edilmemiş ve süresinin dolmamış olduğu doğrulanır. Böylece tek bir cihazın oturumu kapatılabilir.
/// </summary>
public sealed class UserSession
{
    public const int MaxIpAddressLength = 45;

    /// <summary>Oturum kullanılmadan bu kadar kalırsa sona erer (kayan süre; "Beni hatırla" süresiyle aynı).</summary>
    public static readonly TimeSpan IdleLifetime = TimeSpan.FromDays(30);

    /// <summary><see cref="LastSeenAt"/> en fazla bu aralıkla güncellenir (yazma yükünü sınırlar).</summary>
    public static readonly TimeSpan TouchInterval = TimeSpan.FromMinutes(5);

    private UserSession()
    {
    }

    public UserSession(Guid userId, Guid? deviceId, string? ipAddress, DateTime nowUtc)
    {
        Id = Guid.CreateVersion7();
        UserId = userId;
        DeviceId = deviceId;
        IpAddress = ipAddress is { Length: > MaxIpAddressLength } ? ipAddress[..MaxIpAddressLength] : ipAddress;
        CreatedAt = nowUtc;
        LastSeenAt = nowUtc;
        ExpiresAt = nowUtc + IdleLifetime;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public Guid? DeviceId { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime LastSeenAt { get; private set; }

    public DateTime ExpiresAt { get; private set; }

    public string? IpAddress { get; private set; }

    public DateTime? RevokedAt { get; private set; }

    public bool IsActive(DateTime nowUtc) => RevokedAt is null && nowUtc < ExpiresAt;

    /// <summary>Etkinliği kaydeder; son kayıttan <see cref="TouchInterval"/> geçmediyse değişiklik yapmaz.</summary>
    /// <returns>Kayıt değiştiyse <see langword="true"/>.</returns>
    public bool Touch(DateTime nowUtc, string? ipAddress)
    {
        if (!IsActive(nowUtc) || nowUtc - LastSeenAt < TouchInterval)
        {
            return false;
        }

        LastSeenAt = nowUtc;
        ExpiresAt = nowUtc + IdleLifetime;
        if (ipAddress is not null)
        {
            IpAddress = ipAddress.Length > MaxIpAddressLength ? ipAddress[..MaxIpAddressLength] : ipAddress;
        }

        return true;
    }

    /// <summary>Oturumu kapatır; zaten kapalıysa ilk kapanış zamanı korunur.</summary>
    public void Revoke(DateTime nowUtc) => RevokedAt ??= nowUtc;
}
