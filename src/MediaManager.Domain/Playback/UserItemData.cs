namespace MediaManager.Domain.Playback;

/// <summary>
/// Kullanıcının bir medya öğesiyle ilgili durumu (ADR-0012). İzleme kuralları (P0 §7):
/// <list type="bullet">
/// <item>İzlenen kısım devam eşiğinin (%5) altındaysa ilerleme tutulmaz; öğe "Devam Et"te görünmez.</item>
/// <item>Devam eşiği ile tamamlanma eşiği (%90) arasında konum kaydedilir.</item>
/// <item>Tamamlanma eşiğine ulaşınca öğe izlendi olur, konum sıfırlanır ve "Devam Et"ten çıkar.
/// Oynatma sayısı yalnızca bu geçişte bir kez artar.</item>
/// </list>
/// Favori ve izleme listesi kullanıcının kendi listeleridir (İB 9.2); oynatma durumundan bağımsızdır.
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

    public bool IsFavorite { get; private set; }

    /// <summary>Favoriye eklenme zamanı (liste sırası); favori değilse <c>null</c>.</summary>
    public DateTime? FavoriteAddedAt { get; private set; }

    public bool InWatchlist { get; private set; }

    /// <summary>İzleme listesine eklenme zamanı; listede değilse <c>null</c>.</summary>
    public DateTime? WatchlistAddedAt { get; private set; }

    /// <summary>Favori durumunu ayarlar; zaten aynıysa eklenme zamanı değişmez.</summary>
    public void SetFavorite(bool value, DateTime nowUtc)
    {
        if (IsFavorite == value)
        {
            return;
        }

        IsFavorite = value;
        FavoriteAddedAt = value ? nowUtc : null;
    }

    /// <summary>İzleme listesi durumunu ayarlar; zaten aynıysa eklenme zamanı değişmez.</summary>
    public void SetWatchlist(bool value, DateTime nowUtc)
    {
        if (InWatchlist == value)
        {
            return;
        }

        InWatchlist = value;
        WatchlistAddedAt = value ? nowUtc : null;
    }

    /// <summary>Oynatıcının bildirdiği konumu eşiklere göre işler.</summary>
    /// <param name="position">Oynatma konumu.</param>
    /// <param name="duration">İçeriğin süresi (analiz sonucundan; istemciden değil).</param>
    /// <param name="thresholds">Yapılandırılmış eşikler.</param>
    /// <param name="nowUtc">Şimdiki zaman.</param>
    public ProgressOutcome ReportProgress(TimeSpan position, TimeSpan duration, WatchThresholds thresholds, DateTime nowUtc)
    {
        if (duration <= TimeSpan.Zero || position < TimeSpan.Zero)
        {
            return ProgressOutcome.Ignored;
        }

        var ratio = Math.Min(1, position / duration);

        if (ratio >= thresholds.Completed)
        {
            // Aynı izlemenin tekrarlanan raporları (zaten izlendi ve konum sıfır) sayacı yeniden artırmaz.
            if (!IsPlayed || PositionTicks > 0)
            {
                PlayCount++;
            }

            IsPlayed = true;
            PositionTicks = 0;
            LastPlayedAt = nowUtc;
            return ProgressOutcome.Completed;
        }

        if (ratio < thresholds.ResumeMinimum)
        {
            PositionTicks = 0;
            return ProgressOutcome.BelowResumeThreshold;
        }

        PositionTicks = position.Ticks;
        LastPlayedAt = nowUtc;
        return ProgressOutcome.InProgress;
    }
}
