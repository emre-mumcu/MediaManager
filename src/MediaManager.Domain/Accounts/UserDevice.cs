namespace MediaManager.Domain.Accounts;

/// <summary>
/// Kullanıcının giriş yaptığı tarayıcı/cihaz (Database-Design §3.1). Kimliği tarayıcıdaki kalıcı cihaz çerezinde tutulur;
/// aynı cihazdan yapılan girişler aynı kayda bağlanır. Yeni cihaz bildirimi İB 5.6'da eklenir.
/// </summary>
public sealed class UserDevice
{
    public const int MaxNameLength = 100;

    private UserDevice()
    {
        Name = string.Empty;
    }

    public UserDevice(Guid userId, string name, DateTime nowUtc)
    {
        Id = Guid.CreateVersion7();
        UserId = userId;
        Name = Normalize(name);
        FirstSeenAt = nowUtc;
        LastSeenAt = nowUtc;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>Tarayıcı ve işletim sisteminden türetilir (ör. "Edge · Windows").</summary>
    public string Name { get; private set; }

    public DateTime FirstSeenAt { get; private set; }

    public DateTime LastSeenAt { get; private set; }

    public void Seen(DateTime nowUtc) => LastSeenAt = nowUtc;

    private static string Normalize(string name)
    {
        var trimmed = name.Trim();
        return trimmed.Length switch
        {
            0 => "?",
            > MaxNameLength => trimmed[..MaxNameLength],
            _ => trimmed,
        };
    }
}
