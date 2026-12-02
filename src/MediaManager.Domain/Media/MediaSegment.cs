using MediaManager.Domain.Common;

namespace MediaManager.Domain.Media;

/// <summary>Atlanabilir bölüm türü. Değerler veritabanında saklanır; değiştirilmez.</summary>
public enum MediaSegmentType
{
    Intro = 1,
    Outro = 2,
    Recap = 3,
}

/// <summary>
/// Dosyadaki atlanabilir bölüm (Database-Design §3: intro, outro, özet). İlk sürümde elle işaretlenir (P0 §7); dosya başına her türden
/// bir tane. Oynatıcı içindeyken "Atla" düğmesi gösterir; bölümde outro başlayınca "Sıradaki bölüm" geri sayımı başlar (İB 7.7).
/// </summary>
public sealed class MediaSegment
{
    private MediaSegment()
    {
    }

    public MediaSegment(Guid mediaFileId, MediaSegmentType type, TimeSpan start, TimeSpan end)
    {
        Id = Guid.CreateVersion7();
        MediaFileId = mediaFileId;
        Type = type;
        Change(start, end);
    }

    public Guid Id { get; private set; }

    public Guid MediaFileId { get; private set; }

    public MediaSegmentType Type { get; private set; }

    public long StartTicks { get; private set; }

    public long EndTicks { get; private set; }

    public TimeSpan Start => TimeSpan.FromTicks(StartTicks);

    public TimeSpan End => TimeSpan.FromTicks(EndTicks);

    /// <summary>Zamanları değiştirir; başlangıç negatif olamaz ve bitişten önce olmalıdır.</summary>
    public void Change(TimeSpan start, TimeSpan end)
    {
        if (start < TimeSpan.Zero || end <= start)
        {
            throw new DomainException("Atlanabilir bölümün başlangıcı bitişinden önce ve sıfır ya da daha büyük olmalıdır.");
        }

        StartTicks = start.Ticks;
        EndTicks = end.Ticks;
    }
}
