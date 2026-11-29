namespace MediaManager.Domain.Playback;

/// <summary>
/// Kullanıcının bir medya öğesiyle ilgili durumu (ADR-0012). İzleme eşiklerine (%5 / %90) göre
/// ilerleme kuralları İB 3.5'te eklenir; favori ve izleme listesi Phase 9'da gelir.
/// </summary>
public sealed class UserItemData
{
    private UserItemData()
    {
    }

    public UserItemData(Guid userId, Guid mediaItemId)
    {
        UserId = userId;
        MediaItemId = mediaItemId;
    }

    public Guid UserId { get; private set; }

    public Guid MediaItemId { get; private set; }

    /// <summary>Kaldığı yer; 0 = ilerleme yok.</summary>
    public long PositionTicks { get; private set; }

    public bool IsPlayed { get; private set; }

    public int PlayCount { get; private set; }

    public DateTime? LastPlayedAt { get; private set; }
}
