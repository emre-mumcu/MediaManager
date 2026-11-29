using MediaManager.Domain.Common;

namespace MediaManager.Domain.Media;

/// <summary>Dosyanın diskteki durumu. Değerler veritabanında saklandığı için değiştirilmez.</summary>
public enum MediaFileState
{
    Present = 1,
    Missing = 2,
    Unreadable = 3,
}

/// <summary>
/// Bir medya öğesine ait fiziksel dosya. Yol, kütüphane klasörüne <b>göreli</b> tutulur; mutlak yol veya
/// üst dizine çıkan (<c>..</c>) bölüm kabul edilmez (Risks.md S3, ilk savunma hattı).
/// </summary>
public sealed class MediaFile
{
    public const int MaxRelativePathLength = 1024;

    private readonly List<MediaStream> _streams = [];

    private MediaFile()
    {
        RelativePath = string.Empty;
    }

    internal MediaFile(Guid mediaItemId, Guid libraryFolderId, string relativePath, long sizeBytes, DateTime modifiedAtUtc)
    {
        Id = Guid.CreateVersion7();
        MediaItemId = mediaItemId;
        LibraryFolderId = libraryFolderId;
        RelativePath = ValidateRelativePath(relativePath);
        State = MediaFileState.Present;
        SetFileInfo(sizeBytes, modifiedAtUtc);
    }

    public Guid Id { get; private set; }

    public Guid MediaItemId { get; private set; }

    public Guid LibraryFolderId { get; private set; }

    /// <summary>Klasöre göreli yol; ayraç olarak <c>\</c> kullanılır.</summary>
    public string RelativePath { get; private set; }

    public long SizeBytes { get; private set; }

    /// <summary>Dosya sistemindeki son değiştirilme zamanı (UTC).</summary>
    public DateTime ModifiedAt { get; private set; }

    public MediaFileState State { get; private set; }

    public DateTime? MissingSince { get; private set; }

    /// <summary>FFprobe <c>format_name</c> değeri (ör. <c>mov,mp4,m4a,3gp,3g2,mj2</c>).</summary>
    public string? Container { get; private set; }

    public long? DurationTicks { get; private set; }

    /// <summary>Toplam bit hızı (bit/sn).</summary>
    public long? Bitrate { get; private set; }

    /// <summary>Boşsa dosya henüz analiz edilmemiştir (probe kuyruğu, ADR-0016).</summary>
    public DateTime? ProbedAt { get; private set; }

    public string? ProbeError { get; private set; }

    public IReadOnlyCollection<MediaStream> Streams => _streams;

    /// <summary>Boyut veya değiştirilme zamanı farklıysa bilgileri günceller ve yeniden analiz gerektirir.</summary>
    /// <returns>Dosya değiştiyse <c>true</c>.</returns>
    public bool UpdateFileInfo(long sizeBytes, DateTime modifiedAtUtc)
    {
        if (sizeBytes == SizeBytes && modifiedAtUtc == ModifiedAt)
        {
            return false;
        }

        SetFileInfo(sizeBytes, modifiedAtUtc);
        ProbedAt = null;
        ProbeError = null;
        return true;
    }

    /// <summary>Başarılı FFprobe analizinin sonucunu kaydeder; önceki akışların yerini alır.</summary>
    public void RecordProbe(string? container, TimeSpan? duration, long? bitrate, IEnumerable<MediaStream> streams, DateTime nowUtc)
    {
        var list = streams.ToList();
        if (list.GroupBy(stream => stream.StreamIndex).Any(group => group.Count() > 1))
        {
            throw new DomainException("Aynı akış indeksi birden fazla kez verilemez.");
        }

        Container = container;
        DurationTicks = duration?.Ticks;
        Bitrate = bitrate;
        _streams.Clear();
        _streams.AddRange(list);
        ProbedAt = nowUtc;
        ProbeError = null;
    }

    /// <summary>Analiz başarısız oldu (bozuk dosya vb.). Yeniden denenmemesi için zaman damgası yazılır.</summary>
    public void RecordProbeFailure(string error, DateTime nowUtc)
    {
        ProbeError = error.Length <= MaxProbeErrorLength ? error : error[..MaxProbeErrorLength];
        ProbedAt = nowUtc;
    }

    public const int MaxProbeErrorLength = 1000;

    public static string ValidateRelativePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || relativePath.Length > MaxRelativePathLength)
        {
            throw new DomainException($"Göreli dosya yolu 1–{MaxRelativePathLength} karakter olmalıdır.");
        }

        var normalized = relativePath.Replace('/', '\\');
        if (Path.IsPathRooted(normalized) || normalized.Contains(':', StringComparison.Ordinal))
        {
            throw new DomainException($"Dosya yolu klasöre göreli olmalıdır: '{relativePath}'");
        }

        if (normalized.Split('\\').Any(segment => segment is "" or "." or ".."))
        {
            throw new DomainException($"Dosya yolunda boş, '.' veya '..' bölümü olamaz: '{relativePath}'");
        }

        return normalized;
    }

    private void SetFileInfo(long sizeBytes, DateTime modifiedAtUtc)
    {
        if (sizeBytes < 0)
        {
            throw new DomainException("Dosya boyutu negatif olamaz.");
        }

        SizeBytes = sizeBytes;
        ModifiedAt = modifiedAtUtc;
    }
}
