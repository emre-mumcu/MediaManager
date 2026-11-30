namespace MediaManager.Domain.Operations;

/// <summary>Bildirim türü. Değerler veritabanında saklandığı için değiştirilmez.</summary>
public enum NotificationType
{
    /// <summary>Hesaba daha önce görülmemiş bir cihazdan giriş yapıldı (Architecture §5.3).</summary>
    NewDeviceSignIn = 1,

    /// <summary>Bir medya kaynağı çevrimdışı oldu, erişim reddedildi veya yeniden bağlandı (Architecture §6.2; yöneticilere).</summary>
    SourceStatusChanged = 2,
}

/// <summary>
/// Kullanıcıya uygulama içi bildirim (Database-Design §3.7). Metin saklanmaz: <see cref="MessageKey"/> bir kaynak
/// anahtarıdır ve okunduğu anda kullanıcının diliyle üretilir. Bildirim zili İB 9.3'te gelir; kayıtlar İB 5.6'dan
/// itibaren yazılır.
/// </summary>
public sealed class Notification
{
    public const int MaxMessageKeyLength = 100;
    public const int MaxArgsJsonLength = 2000;
    public const int MaxLinkUrlLength = 500;

    private Notification()
    {
        MessageKey = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public NotificationType Type { get; private set; }

    public string MessageKey { get; private set; }

    /// <summary>Metindeki yer tutucuların değerleri (JSON dizi); hassas veri içeremez.</summary>
    public string? ArgsJson { get; private set; }

    /// <summary>Uygulama içi bağlantı (ör. <c>account/sessions</c>).</summary>
    public string? LinkUrl { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? ReadAt { get; private set; }

    public static Notification Create(Guid userId, NotificationType type, string messageKey, string? argsJson, string? linkUrl, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(messageKey);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(messageKey.Length, MaxMessageKeyLength);
        if (argsJson is { Length: > MaxArgsJsonLength })
        {
            throw new ArgumentOutOfRangeException(nameof(argsJson));
        }

        if (linkUrl is { Length: > MaxLinkUrlLength })
        {
            throw new ArgumentOutOfRangeException(nameof(linkUrl));
        }

        return new Notification
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            Type = type,
            MessageKey = messageKey,
            ArgsJson = argsJson,
            LinkUrl = linkUrl,
            CreatedAt = nowUtc,
        };
    }

    /// <summary>Okundu olarak işaretler; ilk okunma zamanı korunur.</summary>
    public void MarkRead(DateTime nowUtc) => ReadAt ??= nowUtc;
}
